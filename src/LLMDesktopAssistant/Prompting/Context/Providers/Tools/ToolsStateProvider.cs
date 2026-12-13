using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Services.Prompting;
using LLMDesktopAssistant.Tools;

namespace LLMDesktopAssistant.Prompting.Context.Providers.Tools
{
	/// <summary>
	/// Captures the tools section state: the visible tools of the agent and the names of its announced tools.
	/// The cache is invalidated by the prompt composer, not by this provider.
	/// </summary>
	[ChatService(typeof(IPromptSectionStateProvider<ToolsSectionState>))]
	public class ToolsStateProvider(
		IAddonSetCollector<ToolInfo> toolsetCollector) : IPromptSectionStateProvider<ToolsSectionState>
	{
		/// <inheritdoc/>
		public Task<ToolsSectionState?> CaptureStateAsync(ChatAgentDescriptor agent,
			CancellationToken cancellationToken = default)
		{
			var items = new List<ToolItem>();
			var hiddenNames = new List<string>();

			// An adaptive addon has no discovery channel outside a hybrid prompt, so it stays silent there.
			bool announceAdaptive = agent.Context.PromptMode == PromptContextMode.Hybrid;

			foreach (var tool in toolsetCollector.GetAddonsForAgent(agent))
			{
				switch (tool.Visibility ?? AddonVisibility.Visible)
				{
					case AddonVisibility.Visible:
						items.Add(new ToolItem
						{
							Name = tool.Name,
							Description = tool.Description,
							ArgumentSchema = tool.ArgumentSchema.ToJsonString()
						});
						break;

					case AddonVisibility.NameAnnounced:
						hiddenNames.Add(tool.Name);
						break;

					case AddonVisibility.Adaptive when announceAdaptive:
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
