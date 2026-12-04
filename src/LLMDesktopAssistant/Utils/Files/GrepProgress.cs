namespace LLMDesktopAssistant.Utils.Files
{
	/// <summary>
	/// A live look at a running search, for a progress bar and a status line.
	/// </summary>
	/// <param name="ScannedFiles">The number of files opened so far.</param>
	/// <param name="MatchedFiles">The number of files that produced a match so far.</param>
	/// <param name="MatchCount">The number of regex matches found so far.</param>
	public readonly record struct GrepProgress(int ScannedFiles, int MatchedFiles, int MatchCount);
}
