namespace LLMDesktopAssistant.Utils.Files
{
	/// <summary>
	/// The lines one file contributed to a search result.
	/// </summary>
	public sealed class GrepFileMatch
	{
		/// <summary>
		/// The absolute path of the file.
		/// </summary>
		public required string FullPath { get; init; }

		/// <summary>
		/// The path relative to the caller's working directory, ready to be read back.
		/// </summary>
		public required string RelativePath { get; init; }

		/// <summary>
		/// The matched and context lines, in file order.
		/// </summary>
		public required IReadOnlyList<GrepLine> Lines { get; init; }

		/// <summary>
		/// The number of regex matches in the file, context lines excluded.
		/// </summary>
		public int MatchCount { get; init; }

		/// <summary>
		/// The number of context lines in <see cref="Lines"/>.
		/// </summary>
		public int ContextCount { get; init; }

		/// <summary>
		/// True when the per-file line limit cut the file's matches.
		/// </summary>
		public bool Truncated { get; init; }
	}
}
