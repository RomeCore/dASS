using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Prompting.Context.AddonItems;
using LLMDesktopAssistant.Prompting.Footprints;

namespace LLMDesktopAssistant.Prompting.Context.Providers.MemoryBlocks
{
	/// <summary>
	/// Splits the memory blocks section into its item renders, its announced name lines and its wrapper.
	/// </summary>
	/// <remarks>
	/// A memory block is announced with its name, description, access and types; its usage contract reaches the
	/// model only when it is read through `addon-use`.
	/// </remarks>
	[ChatService(typeof(IPromptSectionFootprintProvider<MemoryBlocksSectionState>))]
	public class MemoryBlocksFootprintProvider(
		IPromptSectionStateRenderer<MemoryBlocksSectionState> renderer,
		AddonFragments fragments) : IPromptSectionFootprintProvider<MemoryBlocksSectionState>
	{
		/// <inheritdoc/>
		public PromptSectionFootprint Account(MemoryBlocksSectionState state) =>
			PromptSectionFootprint.Compute(
				renderer.Render(state).Text,
				fragments.RenderMemoryBlocks(state.Items),
				fragments.RenderNameLines(state.HiddenNames));
	}
}
