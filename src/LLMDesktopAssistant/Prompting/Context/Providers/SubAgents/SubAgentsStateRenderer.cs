using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Prompting.Context.AddonItems;

namespace LLMDesktopAssistant.Prompting.Context.Providers.SubAgents
{
	/// <summary>
	/// Renders the sub-agents section state into a snapshot (text only).
	/// </summary>
	/// <remarks>
	/// Each sub-agent is rendered by its own template and the section receives finished blocks, so the prompt
	/// token audit can price one sub-agent without rendering the section around it.
	/// </remarks>
	[ChatService(typeof(IPromptSectionStateRenderer<SubAgentsSectionState>))]
	public class SubAgentsStateRenderer(
		ITemplateLibraryAccessor templates,
		AddonFragments fragments
	) : IPromptSectionStateRenderer<SubAgentsSectionState>
	{
		/// <inheritdoc/>
		public SystemPromptSnapshot Render(SubAgentsSectionState state)
		{
			return templates.GetTextTemplate("sub_agents_system_section").Render(new
			{
				sub_agents = state.Items.Count > 0
					? fragments.RenderSubAgents(state.Items)
					: null,
				hidden_sub_agents = state.HiddenNames.Count > 0
					? fragments.RenderNameLines(state.HiddenNames)
					: null
			});
		}
	}
}
