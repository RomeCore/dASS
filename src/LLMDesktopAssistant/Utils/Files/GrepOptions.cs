using LLMDesktopAssistant.Utils.Patterns;

namespace LLMDesktopAssistant.Utils.Files
{
	/// <summary>
	/// What a content search looks for and how far it is allowed to go.
	/// </summary>
	/// <remarks>
	/// A limit of zero means "no limit" everywhere, matching the glob walk. The include pattern is not
	/// here: it is the pattern of the <see cref="GlobSearch"/> the walk runs, so the file set is
	/// resolved before the engine is called and the engine never repeats the match.
	/// </remarks>
	public sealed class GrepOptions
	{
		/// <summary>
		/// The .NET regular expression, or the literal text when <see cref="FixedStrings"/> is set.
		/// </summary>
		public required string Pattern { get; init; }

		/// <summary>
		/// Treats the pattern as a literal string instead of a regular expression.
		/// </summary>
		public bool FixedStrings { get; init; }

		/// <summary>
		/// Requires a word boundary on both sides of the pattern.
		/// </summary>
		public bool WholeWord { get; init; }

		/// <summary>
		/// Makes the match case-insensitive.
		/// </summary>
		public bool IgnoreCase { get; init; }

		/// <summary>
		/// Emits one entry per regex match instead of one per matching line.
		/// </summary>
		/// <remarks>
		/// The line is repeated for every occurrence, with its own column and matched text. Context
		/// lines are still deduplicated by line number.
		/// </remarks>
		public bool OnlyMatching { get; init; }

		/// <summary>
		/// The number of lines to include before each match.
		/// </summary>
		public int BeforeContext { get; init; }

		/// <summary>
		/// The number of lines to include after each match.
		/// </summary>
		public int AfterContext { get; init; }

		/// <summary>
		/// The maximum length of a returned line, or zero for no truncation.
		/// </summary>
		public int MaxLineLength { get; init; } = 500;

		/// <summary>
		/// Files larger than this are skipped, or zero for no size limit.
		/// </summary>
		public long MaxFileSizeBytes { get; init; } = 2L * 1024 * 1024;

		/// <summary>
		/// The maximum number of matching files, or zero for no limit.
		/// </summary>
		public int LimitFiles { get; init; }

		/// <summary>
		/// The maximum number of matching lines per file, or zero for no limit.
		/// </summary>
		/// <remarks>
		/// Context lines do not count: a context budget would eat the matches it was meant to explain.
		/// </remarks>
		public int LimitLinesPerFile { get; init; }

		/// <summary>
		/// Names a walk skips without descending into them.
		/// </summary>
		public GlobTextSet Ignore { get; init; } = GlobTextSet.DefaultIgnore;

		/// <summary>
		/// Path patterns, relative to the search's starting path, whose files are dropped.
		/// </summary>
		/// <remarks>
		/// Applied after the walk, so it never saves traversal time - <see cref="Ignore"/> does that.
		/// </remarks>
		public IReadOnlyList<GlobPattern> Exclude { get; init; } = [];
	}
}
