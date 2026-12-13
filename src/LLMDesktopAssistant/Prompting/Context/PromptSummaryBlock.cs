namespace LLMDesktopAssistant.Prompting.Context
{
	/// <summary>
	/// The one place that knows how a summary checkpoint is wrapped when the composer sends it to the model.
	/// </summary>
	/// <remarks>
	/// The block travels as a user message of its own, right after the system message, so it is prompt state that
	/// never appears in the header text. The merge and the audit both spell it here, otherwise the preview and the
	/// request would disagree by a tag.
	/// </remarks>
	public static class PromptSummaryBlock
	{
		/// <summary>
		/// The tag the block is wrapped in.
		/// </summary>
		public const string Tag = "summary";

		/// <summary>
		/// Wraps the context of a summary checkpoint into the text the model receives.
		/// </summary>
		/// <param name="context">The checkpoint context.</param>
		/// <returns>The wrapped block.</returns>
		public static string Format(string context) => $"<{Tag}>\n{context}\n</{Tag}>";
	}
}
