using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Prompting.Context.Providers.MemoryBlocks;
using LLMDesktopAssistant.Prompting.Context.Providers.Skills;
using LLMDesktopAssistant.Prompting.Context.Providers.SubAgents;
using LLMDesktopAssistant.Prompting.Context.Providers.Tools;

namespace LLMDesktopAssistant.Prompting.Context.AddonItems
{
	/// <summary>
	/// Renders one addon on its own, outside the section it belongs to.
	/// </summary>
	/// <remarks>
	/// A section takes these finished fragments and emits them, and the prompt token audit estimates the same
	/// fragments one by one. Both go through this service, so the text the model reads and the number the card
	/// shows cannot drift apart: the template ids and the shapes of their contexts live here only.
	/// </remarks>
	[ChatService(typeof(AddonFragments))]
	public class AddonFragments(
		ITemplateLibraryAccessor templates)
	{
		/// <summary>
		/// The template that renders the definition block of a skill.
		/// </summary>
		public const string SkillDefinitionId = "skill_definition";

		/// <summary>
		/// The template that renders the definition block of a sub-agent.
		/// </summary>
		public const string SubAgentDefinitionId = "sub_agent_definition";

		/// <summary>
		/// The template that renders the definition block of a memory block.
		/// </summary>
		public const string MemoryBlockDefinitionId = "memory_block_definition";

		/// <summary>
		/// The template that renders the canonical text form of a tool definition.
		/// </summary>
		public const string ToolDefinitionId = "tool_definition";

		/// <summary>
		/// The template that renders the line an addon gets in a by-name list.
		/// </summary>
		public const string NameLineId = "addon_by_name_line";

		/// <summary>
		/// Renders the definition block of one skill.
		/// </summary>
		/// <param name="item">The skill to render.</param>
		/// <returns>The rendered fragment.</returns>
		public string RenderSkill(SkillItem item) =>
			templates.GetTextTemplate(SkillDefinitionId).Render(new { skill = Project(item) });

		/// <summary>
		/// Renders the definition blocks of a list of skills, reusing one template lookup.
		/// </summary>
		/// <param name="items">The skills to render.</param>
		/// <returns>One rendered fragment per skill, in the given order.</returns>
		public string[] RenderSkills(IEnumerable<SkillItem> items)
		{
			var template = templates.GetTextTemplate(SkillDefinitionId);
			return [.. items.Select(item => template.Render(new { skill = Project(item) }))];
		}

		/// <summary>
		/// Renders the definition block of one sub-agent.
		/// </summary>
		/// <param name="item">The sub-agent to render.</param>
		/// <returns>The rendered fragment.</returns>
		public string RenderSubAgent(SubAgentItem item) =>
			templates.GetTextTemplate(SubAgentDefinitionId).Render(new { sub_agent = Project(item) });

		/// <summary>
		/// Renders the definition blocks of a list of sub-agents, reusing one template lookup.
		/// </summary>
		/// <param name="items">The sub-agents to render.</param>
		/// <returns>One rendered fragment per sub-agent, in the given order.</returns>
		public string[] RenderSubAgents(IEnumerable<SubAgentItem> items)
		{
			var template = templates.GetTextTemplate(SubAgentDefinitionId);
			return [.. items.Select(item => template.Render(new { sub_agent = Project(item) }))];
		}

		/// <summary>
		/// Renders the definition block of one memory block.
		/// </summary>
		/// <param name="item">The memory block to render.</param>
		/// <returns>The rendered fragment.</returns>
		public string RenderMemoryBlock(MemoryBlockItem item) =>
			templates.GetTextTemplate(MemoryBlockDefinitionId).Render(new { block = Project(item) });

		/// <summary>
		/// Renders the definition blocks of a list of memory blocks, reusing one template lookup.
		/// </summary>
		/// <param name="items">The memory blocks to render.</param>
		/// <returns>One rendered fragment per memory block, in the given order.</returns>
		public string[] RenderMemoryBlocks(IEnumerable<MemoryBlockItem> items)
		{
			var template = templates.GetTextTemplate(MemoryBlockDefinitionId);
			return [.. items.Select(item => template.Render(new { block = Project(item) }))];
		}

		/// <summary>
		/// Renders the canonical text form of one tool definition. The result is a counting form only: a visible
		/// tool is sent as an entry of the JSON tools array, never as prompt text.
		/// </summary>
		/// <param name="item">The tool to render.</param>
		/// <returns>The rendered fragment.</returns>
		public string RenderTool(ToolItem item) =>
			templates.GetTextTemplate(ToolDefinitionId).Render(new
			{
				name = item.Name,
				description = item.Description,
				arguments = item.ArgumentSchema
			});

		/// <summary>
		/// Renders the line one addon gets in a by-name list.
		/// </summary>
		/// <param name="name">The name of the addon.</param>
		/// <returns>The rendered fragment.</returns>
		public string RenderNameLine(string name) =>
			templates.GetTextTemplate(NameLineId).Render(new { name });

		/// <summary>
		/// Renders the lines a list of addons gets in a by-name list, reusing one template lookup.
		/// </summary>
		/// <param name="names">The names of the addons.</param>
		/// <returns>One rendered fragment per name, in the given order.</returns>
		public string[] RenderNameLines(IEnumerable<string> names)
		{
			var template = templates.GetTextTemplate(NameLineId);
			return [.. names.Select(name => template.Render(new { name }))];
		}

		/// <summary>
		/// Projects an item into the shape the templates address: the template accessor looks keys up by their
		/// exact name, so a section field is named in snake case here and nowhere else.
		/// </summary>
		private static object Project(SkillItem item) => new
		{
			name = item.Name,
			description = item.Description,
			path = item.Path,
			body = item.Body,
			is_activated = item.IsActivated
		};

		/// <summary>
		/// Projects an item into the shape the templates address.
		/// </summary>
		private static object Project(SubAgentItem item) => new
		{
			name = item.Name,
			description = item.Description
		};

		/// <summary>
		/// Projects an item into the shape the templates address.
		/// </summary>
		private static object Project(MemoryBlockItem item) => new
		{
			name = item.Name,
			description = item.Description,
			can_read = item.CanRead,
			can_write = item.CanWrite,
			facts_enabled = item.FactsEnabled,
			logs_enabled = item.LogsEnabled
		};
	}
}
