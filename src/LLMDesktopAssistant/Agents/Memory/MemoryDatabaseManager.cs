using System.Collections.Concurrent;
using LLMDesktopAssistant.Data;
using LLMDesktopAssistant.Providers;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Agents.Memory
{
	/// <summary>
	/// Default implementation of <see cref="IMemoryDatabaseManager"/> backed by an
	/// <see cref="AsyncCache{TKey, TValue}"/> keyed by the block data directory and the
	/// embedding model. Changing the embedding model transparently creates a fresh
	/// database instance, and the semantic sector is rebuilt with the new model.
	/// </summary>
	[Service(typeof(IMemoryDatabaseManager))]
	public class MemoryDatabaseManager : IMemoryDatabaseManager, IDisposable
	{
		private readonly IModelManager _modelManager;
		private readonly AsyncCache<(string DataDirectory, string ModelName), MemoryDatabase> _cache;
		private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = [];

		/// <summary>
		/// Initializes a new instance of the <see cref="MemoryDatabaseManager"/> class.
		/// </summary>
		/// <param name="modelManager">The model manager used to resolve embedding models.</param>
		public MemoryDatabaseManager(IModelManager modelManager)
		{
			_modelManager = modelManager;
			_cache = new AsyncCache<(string DataDirectory, string ModelName), MemoryDatabase>(CreateAsync,
				slidingExpirationTime: TimeSpan.FromMinutes(10), cleanupInterval: TimeSpan.FromMinutes(10));
		}

		/// <inheritdoc/>
		public async Task<T> ExecuteAsync<T>(
			MemoryBlockInfo block,
			Func<MemoryDatabase, CancellationToken, Task<T>> operation,
			CancellationToken cancellationToken = default)
		{
			var modelName = _modelManager.GetModel(block.EmbeddingModel ?? string.Empty).Descriptor.FullName;
			var dataDirectory = System.IO.Path.GetFullPath(block.DataDirectory);
			var key = (dataDirectory, modelName);

			var semaphore = _locks.GetOrAdd(dataDirectory, _ => new SemaphoreSlim(1));
			await semaphore.WaitAsync(cancellationToken);

			try
			{
				var db = await _cache.GetAsync(key, cancellationToken);
				return await operation(db, cancellationToken);
			}
			finally
			{
				semaphore.Release();
			}
		}

		/// <inheritdoc/>
		public Task<(int Facts, int Logs)> ClearAsync(
			MemoryBlockInfo block,
			bool clearFacts,
			bool clearLogs,
			CancellationToken cancellationToken = default)
		{
			return ExecuteAsync(block, (db, _) =>
			{
				int facts = 0;
				if (clearFacts)
				{
					facts = db.Facts.Count();
					db.Facts.DeleteAll();
					db.FactIndexes.DeleteAll();
					db.FactSector.Clear();
				}

				int logs = 0;
				if (clearLogs)
				{
					logs = db.Logs.Count();
					db.Logs.DeleteAll();
					db.LogIndexes.DeleteAll();
				}

				return Task.FromResult((facts, logs));
			}, cancellationToken);
		}

		/// <inheritdoc/>
		public async Task ReleaseAsync(MemoryBlockInfo block, CancellationToken cancellationToken = default)
		{
			var dataDirectory = System.IO.Path.GetFullPath(block.DataDirectory);

			foreach (var key in _cache.Keys.Where(key => key.DataDirectory == dataDirectory))
				await _cache.TryRemoveAsync(key);

			cancellationToken.ThrowIfCancellationRequested();
		}

		/// <inheritdoc/>
		public void Dispose()
		{
			foreach (var key in _cache.Keys)
				_cache.TryRemove(key);

			_cache.Dispose();
		}

		private async Task<MemoryDatabase> CreateAsync((string DataDirectory, string ModelName) key, CancellationToken cancellationToken)
		{
			var db = new MemoryDatabase(key.DataDirectory, _modelManager.GetModel(key.ModelName));

			if (!db.FactSector.IsModelActual)
				await db.FactSector.RebuildWithModelAsync();

			return db;
		}
	}
}
