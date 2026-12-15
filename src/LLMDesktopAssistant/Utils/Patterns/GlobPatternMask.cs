namespace LLMDesktopAssistant.Utils.Patterns
{
	/// <summary>
	/// A mask of glob patterns deciding whether a path matches the mask.
	/// A whitelist mask lets only matched paths through; a blacklist mask lets everything except matched paths through.
	/// </summary>
	public sealed class GlobPatternMask
	{
		/// <summary>
		/// Gets the patterns of the mask.
		/// </summary>
		public required ImmutableList<GlobPattern> Patterns { get; init; }

		/// <summary>
		/// Gets a value indicating whether only the matched paths are accepted.
		/// When <see langword="false"/>, the matched paths are rejected instead.
		/// </summary>
		public bool IsWhiteList { get; init; }

		/// <summary>
		/// Determines whether the specified path segments match the mask.
		/// </summary>
		/// <param name="segments">The path segments relative to the root the patterns are written for.</param>
		/// <returns><see langword="true"/> when the path is accepted by the mask.</returns>
		public bool Matches(ReadOnlySpan<string> segments)
		{
			var values = segments.ToArray();
			var matched = Patterns.Any(pattern => pattern.Matches(values));
			return IsWhiteList ? matched : !matched;
		}
	}
}
