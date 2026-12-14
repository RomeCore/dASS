namespace LLMDesktopAssistant.Utils.Files
{
	/// <summary>
	/// The outcome of one content search.
	/// </summary>
	public sealed class GrepResult
	{
		/// <summary>
		/// The files that matched, in walk order.
		/// </summary>
		public IReadOnlyList<GrepFileMatch> Files { get; init; } = [];

		/// <summary>
		/// The number of files opened by the search, including the skipped ones.
		/// </summary>
		public int ScannedFiles { get; init; }

		/// <summary>
		/// The number of regex matches over every reported file.
		/// </summary>
		public int MatchCount { get; init; }

		/// <summary>
		/// The number of context lines over every reported file.
		/// </summary>
		public int ContextLineCount { get; init; }

		/// <summary>
		/// The number of files skipped because they look binary.
		/// </summary>
		public int SkippedBinaryFiles { get; init; }

		/// <summary>
		/// The number of files skipped because they exceed the size limit.
		/// </summary>
		public int SkippedLargeFiles { get; init; }

		/// <summary>
		/// The number of files skipped because they could not be opened.
		/// </summary>
		public int UnreadableFiles { get; init; }

		/// <summary>
		/// True when a limit cut the result, so the caller must not read it as exhaustive.
		/// </summary>
		public bool Truncated { get; init; }
	}
}
