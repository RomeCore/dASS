using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.Agents.Memory;
using LLMDesktopAssistant.LLM.Services;

namespace LLMDesktopAssistant.Prompting.Context.Providers.MemoryBlocks
{
	/// <summary>
	/// Captures the memory blocks section state by collecting the memory blocks enabled for the agent.
	/// </summary>
	[ChatService(typeof(IPromptSectionStateProvider<MemoryBlocksSectionState>))]
	public class MemoryBlocksStateProvider(
		IChatSettingsService chatSettings,
		IAddonSetCollector<MemoryBlockInfo> memoryBlockCollector
		) : IPromptSectionStateProvider<MemoryBlocksSectionState>
	{
		/// <inheritdoc/>
		public Task<MemoryBlocksSectionState?> CaptureStateAsync(ChatAgentDescriptor agent,
			CancellationToken cancellationToken = default)
		{
			var options = chatSettings.Settings.Memory.GetEffectiveMemoryOptions();
			var items = options.EnableMemory && options.ManualControlEnabled && agent.Memory.EnableMemory
				? memoryBlockCollector.GetAddonsForAgent(agent)
					.Where(b => (b.FactsEnabled || b.LogsEnabled) && (b.AllowsReading() || b.AllowsWriting()))
					.Select(b => new MemoryBlockItem
					{
						Name = b.Name,
						Description = b.Description,
						CanRead = b.AllowsReading(),
						CanWrite = b.AllowsWriting(),
						FactsEnabled = b.FactsEnabled,
						LogsEnabled = b.LogsEnabled
					})
					.ToList()
				: [];

			return Task.FromResult<MemoryBlocksSectionState?>(new MemoryBlocksSectionState
			{
				Items = [.. items.OrderBy(b => b.Name, StringComparer.Ordinal)]
			});
		}
	}
}
