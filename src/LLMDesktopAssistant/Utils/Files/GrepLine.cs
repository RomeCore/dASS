namespace LLMDesktopAssistant.Utils.Files
{
	/// <summary>
	/// One line of a search result: a match, or a context line around one.
	/// </summary>
	public sealed class GrepLine
	{
		/// <summary>
		/// The 1-based line number in the file.
		/// </summary>
		public required int Number { get; init; }

		/// <summary>
		/// The line text, truncated to the configured maximum length.
		/// </summary>
		public required string Text { get; init; }

		/// <summary>
		/// True when the line only surrounds a match and does not match itself.
		/// </summary>
		public bool IsContext { get; init; }

		/// <summary>
		/// The 1-based column the match starts at, or <see langword="null"/> for a context line.
		/// </summary>
		public int? Column { get; init; }

		/// <summary>
		/// The matched text, or <see langword="null"/> for a context line.
		/// </summary>
		public string? Match { get; init; }

		/// <summary>
		/// True when <see cref="Text"/> was cut by the maximum line length.
		/// </summary>
		public bool IsTruncated { get; init; }
	}
}
