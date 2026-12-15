using LLMDesktopAssistant.Agents.Memory;
using LLMDesktopAssistant.Agents.Settings;
using LLMDesktopAssistant.Agents.SubAgents;
using LLMDesktopAssistant.Prompting.Context.Providers.MemoryBlocks;
using LLMDesktopAssistant.Prompting.Context.Providers.Skills;
using LLMDesktopAssistant.Prompting.Context.Providers.SubAgents;
using LLMDesktopAssistant.Prompting.Context.Providers.Tools;
using LLMDesktopAssistant.Prompting.Skills;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Tools;

namespace LLMDesktopAssistant.Prompting.Context.AddonItems
{
	/// <summary>
	/// Shapes the section item of one addon: the snapshot a section renders.
	/// </summary>
	/// <remarks>
	/// A state provider shapes the items of its whole set, and the prompt token audit shapes a single addon so
	/// that its cost is measured on the same object the prompt is built from. Both come here, so the shaping
	/// exists once per addon kind.
	/// </remarks>
	[Service(typeof(AddonPromptItemFactory))]
	public class AddonPromptItemFactory
	{
		/// <summary>
		/// Builds the skills section item of one skill.
		/// </summary>
		/// <param name="addon">The skill, with its effective injection mode.</param>
		/// <param name="injectionMode">The injection mode the prompt applies to the skill.</param>
		/// <returns>The item the skills section renders.</returns>
		public SkillItem CreateSkill(SkillInfo addon, SkillInjectionMode injectionMode) => new()
		{
			Name = addon.Name,
			Description = addon.Description,
			Path = addon.Path,
			Body = injectionMode is SkillInjectionMode.Default ? null : addon.BodyGetter(addon),
			IsActivated = injectionMode is SkillInjectionMode.FullActivated
		};

		/// <summary>
		/// Builds the sub-agents section item of one sub-agent.
		/// </summary>
		/// <param name="addon">The sub-agent.</param>
		/// <returns>The item the sub-agents section renders.</returns>
		public SubAgentItem CreateSubAgent(SubAgentInfo addon) => new()
		{
			Name = addon.Name,
			Description = addon.Description
		};

		/// <summary>
		/// Builds the memory blocks section item of one memory block.
		/// </summary>
		/// <param name="addon">The memory block.</param>
		/// <param name="mode">The access mode the prompt applies to the block.</param>
		/// <returns>The item the memory blocks section renders.</returns>
		public MemoryBlockItem CreateMemoryBlock(MemoryBlockInfo addon, MemoryBlockAttachmentMode mode) => new()
		{
			Name = addon.Name,
			Description = addon.Description,
			CanRead = mode is MemoryBlockAttachmentMode.Standard or MemoryBlockAttachmentMode.ReadOnly,
			CanWrite = mode is MemoryBlockAttachmentMode.Standard or MemoryBlockAttachmentMode.WriteOnly,
			FactsEnabled = addon.FactsEnabled,
			LogsEnabled = addon.LogsEnabled
		};

		/// <summary>
		/// Builds the tools section item of one tool.
		/// </summary>
		/// <param name="addon">The tool.</param>
		/// <returns>The item the tools section renders.</returns>
		public ToolItem CreateTool(ToolInfo addon) => new()
		{
			Name = addon.Name,
			Description = addon.Description,
			ArgumentSchema = addon.ArgumentSchema.ToJsonString()
		};
	}
}
