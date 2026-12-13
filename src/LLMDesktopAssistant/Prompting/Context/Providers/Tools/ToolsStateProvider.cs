using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Prompting.Context.AddonItems;
using LLMDesktopAssistant.Tools;

namespace LLMDesktopAssistant.Prompting.Context.Providers.Tools
{
	/// <summary>
	/// Captures the tools section state: the visible tools of the agent and the names of its announced tools.
	/// The cache is invalidated by the prompt composer, not by this provider.
	/// </summary>
	[ChatService(typeof(IPromptSectionStateProvider<ToolsSectionState>))]
	public class ToolsStateProvider(
		IAddonSetCollector<ToolInfo> toolsetCollector,
		AddonPromptItemFactory itemFactory) : IPromptSectionStateProvider<ToolsSectionState>
	{
		/// <inheritdoc/>
		public Task<ToolsSectionState?> CaptureStateAsync(ChatAgentDescriptor agent,
			CancellationToken cancellationToken = default)
		{
			var items = new List<ToolItem>();
			var hiddenNames = new List<string>();

			foreach (var tool in toolsetCollector.GetAddonsForAgent(agent))
			{
				switch (AddonPromptVisibility.For(tool.Visibility ?? AddonVisibility.Visible, agent.Context.PromptMode))
				{
					case AddonVisibility.Visible:
						items.Add(itemFactory.CreateTool(tool));
						break;

					case AddonVisibility.NameAnnounced:
						hiddenNames.Add(tool.Name);
						break;
				}
			}

			return Task.FromResult<ToolsSectionState?>(new ToolsSectionState
			{
				Items = [.. items.OrderBy(t => t.Name, StringComparer.Ordinal)],
				HiddenNames = [.. hiddenNames.OrderBy(n => n, StringComparer.Ordinal)]
			});
		}
	}
}
