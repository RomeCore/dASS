using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Prompting.Footprints;

namespace LLMDesktopAssistant.LLM.Services.Prompting
{
	/// <summary>
	/// One line of the prompt audit table: a section, its accounting, and whether it answered at all.
	/// </summary>
	/// <param name="Discriminator">The section discriminator, or one of the audit's own row kinds.</param>
	/// <param name="Name">
	/// The name the row is shown under, taken from the prompt-context addon itself: a scriptable section has no table
	/// to look it up in, and the addon already carries its localized key.
	/// </param>
	/// <param name="Footprint">The accounting of the section.</param>
	/// <param name="Failed">Whether the section refused to capture, so the row carries no numbers.</param>
	public sealed record PromptAuditRow(string Discriminator, LocaleKeyBase Name, PromptSectionFootprint Footprint,
		bool Failed = false)
	{
		/// <summary>
		/// Gets a value indicating whether the row has anything to say about items or names.
		/// </summary>
		/// <remarks>
		/// A section with no addons of its own spends all of its text on its wrapper, so the split columns would be
		/// zeros that mean nothing.
		/// </remarks>
		public bool HasSplit => Footprint.Items > 0 || Footprint.Names > 0;
	}

	/// <summary>
	/// What the system prompt of one agent costs, as one request would send it.
	/// </summary>
	/// <remarks>
	/// <see cref="Total"/> is the single number of the report: everything the request sends as the system prompt -
	/// the header text, the summary block and the tool definitions. The rows are estimated on their own, so their sum
	/// may differ from it by a token or two.
	/// </remarks>
	public sealed record PromptAuditReport
	{
		/// <summary>
		/// The provenance of the text.
		/// </summary>
		public required PromptAuditStatus Status { get; init; }

		/// <summary>
		/// The system prompt text itself.
		/// </summary>
		public required string Text { get; init; }

		/// <summary>
		/// One row per section, in prompt order, plus the summary block when one is in force.
		/// </summary>
		public required ImmutableList<PromptAuditRow> Rows { get; init; }

		/// <summary>
		/// The estimate of everything the request sends as the system prompt: the text, the summary block and the
		/// tools.
		/// </summary>
		public required int Total { get; init; }


	}
}
