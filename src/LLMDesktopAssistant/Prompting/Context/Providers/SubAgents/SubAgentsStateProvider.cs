using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.Agents.SubAgents;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Prompting.Context.AddonItems;

namespace LLMDesktopAssistant.Prompting.Context.Providers.SubAgents
{
	/// <summary>
	/// Captures the sub-agents section state by collecting the sub-agents of the agent: the fully visible ones
	/// and the names of the announced ones.
	/// </summary>
	[ChatService(typeof(IPromptSectionStateProvider<SubAgentsSectionState>))]
	public class SubAgentsStateProvider(
		IAddonSetCollector<SubAgentInfo> subAgentsetCollector,
		AddonPromptItemFactory itemFactory
		) : IPromptSectionStateProvider<SubAgentsSectionState>
	{
		/// <inheritdoc/>
		public Task<SubAgentsSectionState?> CaptureStateAsync(ChatAgentDescriptor agent,
			CancellationToken cancellationToken = default)
		{
			var items = new List<SubAgentItem>();
			var hiddenNames = new List<string>();

			foreach (var subAgent in subAgentsetCollector.GetAddonsForAgent(agent))
			{
				switch (AddonPromptVisibility.For(subAgent.Visibility ?? AddonVisibility.Visible, agent.Context.PromptMode))
				{
					case AddonVisibility.Visible:
						items.Add(itemFactory.CreateSubAgent(subAgent));
						break;

					case AddonVisibility.NameAnnounced:
						hiddenNames.Add(subAgent.Name);
						break;
				}
			}

			return Task.FromResult<SubAgentsSectionState?>(new SubAgentsSectionState
			{
				Items = [.. items.OrderBy(s => s.Name, StringComparer.Ordinal)],
				HiddenNames = [.. hiddenNames.OrderBy(n => n, StringComparer.Ordinal)]
			});
		}
	}
}
