using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using LLMDesktopAssistant.Services;
using RCLargeLanguageModels;
using RCLargeLanguageModels.Embeddings.Database;

namespace LLMDesktopAssistant.Embeddings
{
	/// <summary>
	/// The default <see cref="IEmbeddingDatabaseManager"/>: one sector per path, rebound when the chat's
	/// embedding model changes, with every operation serialized by a per-path semaphore.
	/// </summary>
	/// <remarks>
	/// Rebinding under the semaphore is what keeps two chats from holding two sectors over the same files:
	/// a sector keeps its record count and tombstones in memory and would overwrite the other's metadata.
	/// </remarks>
	[Service(typeof(IEmbeddingDatabaseManager))]
	public class EmbeddingDatabaseManager : IEmbeddingDatabaseManager
	{
		private const string metadataFileName = "metadata.json";
		private const string tombstonesFileName = "tombstones.bin";

		private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = [];
		private readonly ConcurrentDictionary<string, SemanticSector<SemanticEntry>> _sectors = [];
		private readonly ConcurrentDictionary<string, byte> _dropped = [];

		/// <inheritdoc/>
		public async Task<T> ExecuteAsync<T>(
			string path,
			LLModel model,
			Func<SemanticSector<SemanticEntry>, CancellationToken, Task<T>> operation,
			CancellationToken cancellationToken = default)
		{
			var semaphore = _locks.GetOrAdd(path, _ => new SemaphoreSlim(1, 1));
			await semaphore.WaitAsync(cancellationToken);

			try
			{
				// A dropped database is not silently resurrected by a handle that outlived the drop.
				if (_dropped.ContainsKey(path))
					throw new InvalidOperationException($"The embedding database '{path}' was dropped.");

				return await operation(GetSector(path, model), cancellationToken);
			}
			finally
			{
				semaphore.Release();
			}
		}

		/// <inheritdoc/>
		public async Task OpenAsync(string path, LLModel model, CancellationToken cancellationToken = default)
		{
			var semaphore = _locks.GetOrAdd(path, _ => new SemaphoreSlim(1, 1));
			await semaphore.WaitAsync(cancellationToken);

			try
			{
				_dropped.TryRemove(path, out _);
				GetSector(path, model);
			}
			finally
			{
				semaphore.Release();
			}
		}

		/// <inheritdoc/>
		public async Task<bool> DropAsync(string path, CancellationToken cancellationToken = default)
		{
			var semaphore = _locks.GetOrAdd(path, _ => new SemaphoreSlim(1, 1));
			await semaphore.WaitAsync(cancellationToken);

			try
			{
				_sectors.TryRemove(path, out _);
				_dropped[path] = 0;

				if (!Directory.Exists(path))
					return false;

				Directory.Delete(path, recursive: true);
				return true;
			}
			finally
			{
				semaphore.Release();
			}
		}

		/// <inheritdoc/>
		public EmbeddingSectorInfo? TryReadInfo(string path)
		{
			var metadataPath = Path.Combine(path, metadataFileName);
			if (!File.Exists(metadataPath))
				return null;

			SectorMetadataFile? metadata;
			try
			{
				metadata = JsonSerializer.Deserialize<SectorMetadataFile>(File.ReadAllText(metadataPath));
			}
			catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
			{
				// A concurrent SaveMetadata truncates before it writes: a half-read file is not a database.
				return null;
			}

			if (metadata is null)
				return null;

			var tombstones = 0;
			var tombstonesPath = Path.Combine(path, tombstonesFileName);
			if (File.Exists(tombstonesPath))
				tombstones = (int)(new FileInfo(tombstonesPath).Length / sizeof(int));

			return new EmbeddingSectorInfo(metadata.Model ?? string.Empty, metadata.EmbeddingDimension, metadata.Count, tombstones);
		}

		private SemanticSector<SemanticEntry> GetSector(string path, LLModel model)
		{
			if (_sectors.TryGetValue(path, out var cached) &&
				cached.EmbeddingModel.Descriptor.FullName == model.Descriptor.FullName)
				return cached;

			var sector = CreateSector(path, model);
			_sectors[path] = sector;
			return sector;
		}

		private static SemanticSector<SemanticEntry> CreateSector(string path, LLModel model)
		{
			var homePath = Path.GetDirectoryName(path);
			var name = Path.GetFileName(path);

			if (string.IsNullOrEmpty(homePath) || string.IsNullOrEmpty(name))
				throw new ArgumentException($"The embedding database path '{path}' must end with a directory name.", nameof(path));

			var properties = new SemanticSectorProperties<SemanticEntry>
			{
				InputGetter = entry => entry.Text,
			};

			return new SemanticDatabase(homePath, model).CreateSector(name, properties);
		}

		/// <summary>
		/// The on-disk shape of <c>metadata.json</c>, which RCLLM writes and never exposes publicly.
		/// </summary>
		private sealed class SectorMetadataFile
		{
			[JsonPropertyName("embedding_dimension")]
			public int EmbeddingDimension { get; set; }

			[JsonPropertyName("count")]
			public int Count { get; set; }

			[JsonPropertyName("model")]
			public string? Model { get; set; }
		}
	}
}
