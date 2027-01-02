using LLMDesktopAssistant.Data;

namespace LLMDesktopAssistant.Agents.Memory
{
	/// <summary>
	/// Provides centralized access to memory databases, caching them per block data directory
	/// and embedding model. The provider also serializes operations on the same block.
	/// </summary>
	public interface IMemoryDatabaseManager
	{
		/// <summary>
		/// Executes an operation against the memory database of the specified block,
		/// opening and caching the database as needed.
		/// </summary>
		/// <typeparam name="T">The type of the operation result.</typeparam>
		/// <param name="block">The memory block whose database is accessed.</param>
		/// <param name="operation">The operation to execute against the database.</param>
		/// <param name="cancellationToken">The cancellation token to use for this operation.</param>
		/// <returns>A task that represents the asynchronous operation and contains the operation result.</returns>
		Task<T> ExecuteAsync<T>(
			MemoryBlockInfo block,
			Func<MemoryDatabase, CancellationToken, Task<T>> operation,
			CancellationToken cancellationToken = default);

		/// <summary>
		/// Clears the stored data of the specified memory block. Facts are removed from
		/// the database, the keyword index and the semantic sector; logs are removed
		/// from the database and the keyword index.
		/// </summary>
		/// <param name="block">The memory block whose data is cleared.</param>
		/// <param name="clearFacts">Whether to clear the semantic facts of the block.</param>
		/// <param name="clearLogs">Whether to clear the episodic logs of the block.</param>
		/// <param name="cancellationToken">The cancellation token to use for this operation.</param>
		/// <returns>A task that represents the asynchronous operation. The result contains
		/// the number of removed facts and logs respectively.</returns>
		Task<(int Facts, int Logs)> ClearAsync(
			MemoryBlockInfo block,
			bool clearFacts,
			bool clearLogs,
			CancellationToken cancellationToken = default);

		/// <summary>
		/// Drops the cached databases of the specified block and closes them, so the directory of a deleted block
		/// can be removed and a block in the same place starts from an empty database.
		/// </summary>
		/// <param name="block">The memory block whose databases are dropped.</param>
		/// <param name="cancellationToken">The cancellation token to use for this operation.</param>
		Task ReleaseAsync(MemoryBlockInfo block, CancellationToken cancellationToken = default);
	}
}
