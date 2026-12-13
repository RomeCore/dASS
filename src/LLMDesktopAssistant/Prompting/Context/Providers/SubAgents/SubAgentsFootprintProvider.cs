using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Prompting.Context.AddonItems;
using LLMDesktopAssistant.Prompting.Footprints;

namespace LLMDesktopAssistant.Prompting.Context.Providers.SubAgents
{
	/// <summary>
	/// Splits the sub-agents section into its item renders, its announced name lines and its wrapper.
	/// </summary>
	/// <remarks>
	/// A sub-agent has no body in the prompt: the section renders its name and description only, and its
	/// instructions reach the model when it is called.
	/// </remarks>
	[ChatService(typeof(IPromptSectionFootprintProvider<SubAgentsSectionState>))]
	public class SubAgentsFootprintProvider(
		IPromptSectionStateRenderer<SubAgentsSectionState> renderer,
		AddonFragments fragments) : IPromptSectionFootprintProvider<SubAgentsSectionState>
	{
		/// <inheritdoc/>
		public PromptSectionFootprint Account(SubAgentsSectionState state) =>
			PromptSectionFootprint.Compute(
				renderer.Render(state).Text,
				fragments.RenderSubAgents(state.Items),
				fragments.RenderNameLines(state.HiddenNames));
	}
}
