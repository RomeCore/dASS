using RCLargeLanguageModels;
using RCLargeLanguageModels.Embeddings.Database;

namespace LLMDesktopAssistant.Embeddings
{
	/// <summary>
	/// Owns one <see cref="SemanticSector{T}"/> per database path and serializes operations on it.
	/// </summary>
	public interface IEmbeddingDatabaseManager
	{
		/// <summary>
		/// Executes an operation against the database at <paramref name="path"/>, rebinding the sector to
		/// <paramref name="model"/> when the chat's embedding model has changed.
		/// </summary>
		/// <typeparam name="T">The type of the operation result.</typeparam>
		/// <param name="path">The absolute database directory.</param>
		/// <param name="model">The embedding model the chat uses now.</param>
		/// <param name="operation">The operation to execute under the database lock.</param>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns>A task that represents the asynchronous operation and contains its result.</returns>
		Task<T> ExecuteAsync<T>(
			string path,
			LLModel model,
			Func<SemanticSector<SemanticEntry>, CancellationToken, Task<T>> operation,
			CancellationToken cancellationToken = default);

		/// <summary>
		/// Opens (creates when missing) the database at <paramref name="path"/> and binds it to the model,
		/// clearing the dropped marker a previous <see cref="DropAsync"/> left behind.
		/// </summary>
		/// <param name="path">The absolute database directory.</param>
		/// <param name="model">The embedding model the chat uses now.</param>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns>A task that represents the asynchronous operation.</returns>
		Task OpenAsync(string path, LLModel model, CancellationToken cancellationToken = default);

		/// <summary>
		/// Deletes the database directory and invalidates every handle that still points at it.
		/// </summary>
		/// <param name="path">The absolute database directory.</param>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns><see langword="true"/> when the directory existed and was deleted.</returns>
		Task<bool> DropAsync(string path, CancellationToken cancellationToken = default);

		/// <summary>
		/// Reads the stored metadata without opening the database or resolving an embedding model.
		/// </summary>
		/// <param name="path">The absolute database directory.</param>
		/// <returns>The stored state, or <see langword="null"/> when the directory is not a database.</returns>
		EmbeddingSectorInfo? TryReadInfo(string path);
	}
}
