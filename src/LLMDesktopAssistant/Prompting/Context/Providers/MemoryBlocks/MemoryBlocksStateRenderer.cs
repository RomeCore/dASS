using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Prompting.Context.AddonItems;

namespace LLMDesktopAssistant.Prompting.Context.Providers.MemoryBlocks
{
	/// <summary>
	/// Renders the memory blocks section state into a snapshot (text only).
	/// </summary>
	[ChatService(typeof(IPromptSectionStateRenderer<MemoryBlocksSectionState>))]
	public class MemoryBlocksStateRenderer(
		ITemplateLibraryAccessor templates,
		AddonFragments fragments
	) : IPromptSectionStateRenderer<MemoryBlocksSectionState>
	{
		/// <inheritdoc/>
		public SystemPromptSnapshot Render(MemoryBlocksSectionState state)
		{
			return templates.GetTextTemplate("memory_blocks_system_section").Render(new
			{
				memory_blocks = state.Items.Count > 0
					? fragments.RenderMemoryBlocks(state.Items)
					: null,
				hidden_memory_blocks = state.HiddenNames.Count > 0
					? fragments.RenderNameLines(state.HiddenNames)
					: null
			});
		}
	}
}
