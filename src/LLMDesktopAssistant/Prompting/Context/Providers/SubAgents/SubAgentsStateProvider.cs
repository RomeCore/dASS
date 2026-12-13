using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.Agents.SubAgents;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Services.Prompting;

namespace LLMDesktopAssistant.Prompting.Context.Providers.SubAgents
{
	/// <summary>
	/// Captures the sub-agents section state by collecting the sub-agents of the agent: the fully visible ones
	/// and the names of the announced ones.
	/// </summary>
	[ChatService(typeof(IPromptSectionStateProvider<SubAgentsSectionState>))]
	public class SubAgentsStateProvider(
		IAddonSetCollector<SubAgentInfo> subAgentsetCollector
		) : IPromptSectionStateProvider<SubAgentsSectionState>
	{
		/// <inheritdoc/>
		public Task<SubAgentsSectionState?> CaptureStateAsync(ChatAgentDescriptor agent,
			CancellationToken cancellationToken = default)
		{
			var items = new List<SubAgentItem>();
			var hiddenNames = new List<string>();

			// An adaptive addon has no discovery channel outside a hybrid prompt, so it stays silent there.
			bool announceAdaptive = agent.Context.PromptMode == PromptContextMode.Hybrid;

			foreach (var subAgent in subAgentsetCollector.GetAddonsForAgent(agent))
			{
				switch (subAgent.Visibility ?? AddonVisibility.Visible)
				{
					case AddonVisibility.Visible:
						items.Add(new SubAgentItem
						{
							Name = subAgent.Name,
							Description = subAgent.Description
						});
						break;

					case AddonVisibility.NameAnnounced:
						hiddenNames.Add(subAgent.Name);
						break;

					case AddonVisibility.Adaptive when announceAdaptive:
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
