using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents.Memory;

namespace LLMDesktopAssistant.Agents.Settings
{
	/// <summary>
	/// The per-agent memory block set configuration: a block is attached to the agent only when enabled
	/// by an explicit change entry, so the set is disabled by default.
	/// </summary>
	public class MemoryBlockSetConfiguration : AddonSetConfigurationBase<MemoryBlockChange>
	{
		public MemoryBlockSetConfiguration()
		{
			EnabledByDefault = false;
		}
	}
}
