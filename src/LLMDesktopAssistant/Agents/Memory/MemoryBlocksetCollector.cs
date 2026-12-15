using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents.Settings;
using LLMDesktopAssistant.LLM.Services;

namespace LLMDesktopAssistant.Agents.Memory
{
	[ChatService(typeof(IAddonSetCollector<MemoryBlockInfo>))]
	public class MemoryBlocksetCollector(
		IChatSettingsService chatSettings,
		IServiceProvider services
	) : AddonSetCollectorBase<MemoryBlockInfo, MemoryBlockChange>(services)
	{
		protected override AddonTarget ResolveAgentTarget(ChatAgentDescriptor agent)
			=> new(agent.Memory.GetEffectiveMemoryBlockset(chatSettings.Settings), agent.Memory);

		protected override void ApplyChange(MemoryBlockInfo target, MemoryBlockChange change, ChatAgentDescriptor? agent)
		{
			base.ApplyChange(target, change, agent);
			target.Mode = change.Mode ?? target.Mode;
			target.EmbeddingModel = change.EmbeddingModel ?? target.EmbeddingModel;
		}

		protected override void ApplyDefaults(MemoryBlockInfo target, AddonSetConfigurationBase<MemoryBlockChange> config,
			ChatAgentDescriptor? agent)
		{
			base.ApplyDefaults(target, config, agent);

			if (string.IsNullOrWhiteSpace(target.EmbeddingModel))
				target.EmbeddingModel = chatSettings.Settings.Models.GetEffectiveSelection().EmbeddingModel;
		}
	}
}
