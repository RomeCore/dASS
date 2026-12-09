namespace LLMDesktopAssistant.Embeddings
{
	/// <summary>
	/// The state of one embedding database, read from its <c>metadata.json</c> and tombstone file.
	/// </summary>
	/// <param name="Model">The embedding model the stored vectors were produced with.</param>
	/// <param name="Dimensions">The vector size, zero while the database is empty.</param>
	/// <param name="Total">The number of records, deleted ones included.</param>
	/// <param name="Tombstones">The number of deleted records still occupying the files.</param>
	public sealed record EmbeddingSectorInfo(string Model, int Dimensions, int Total, int Tombstones)
	{
		/// <summary>
		/// Gets the number of live records.
		/// </summary>
		public int Active => Total - Tombstones;
	}
}
