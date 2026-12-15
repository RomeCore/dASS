using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents.Settings;
using LLMDesktopAssistant.SourceGenerators;

namespace LLMDesktopAssistant.Agents
{
	[SettingsRoute(nameof(ChatAgentDescriptor.Memory))]
	public partial class AgentMemorySettings : AgentSettingsCategoryBase, IAddonCategorySettings
	{
		private bool _enableMemory = false;
		/// <summary>
		/// Enables or disables the agent memory feature.
		/// </summary>
		public bool EnableMemory
		{
			get => _enableMemory;
			set => SetProperty(ref _enableMemory, value);
		}

		private MemoryBlockSetConfiguration _memoryBlockset = new();
		/// <summary>
		/// Memory blocks attached to the agent: the per-block overrides of the effective memory block set.
		/// </summary>
		[InheritedChatAgentSetting]
		public MemoryBlockSetConfiguration MemoryBlockset
		{
			get => _memoryBlockset;
			set => SetProperty(ref _memoryBlockset, value);
		}
	}
}
