using LLMDesktopAssistant.Prompting.Footprints;

namespace LLMDesktopAssistant.Prompting.Context
{
	/// <summary>
	/// A prompt section that can price its own captured state: the total of the text it renders, and what its
	/// addons contribute to it.
	/// </summary>
	/// <remarks>
	/// The section owns its own grammar and therefore its own fragments, so it is also the only thing that can say
	/// how much of its text belongs to one addon. A section without a footprint provider answers with
	/// <see cref="PromptSectionFootprint.OfText"/>: its text is scaffolding and nothing else.
	/// </remarks>
	public interface IPromptSectionAccountant
	{
		/// <summary>
		/// Estimates the accounting of one captured state.
		/// </summary>
		/// <param name="state">The state to price, captured now or stored on an anchor.</param>
		/// <returns>The accounting of the section.</returns>
		PromptSectionFootprint Account(PromptSectionStateBase state);
	}
}
