using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Prompting.Context.AddonItems;
using LLMDesktopAssistant.Prompting.Footprints;
using LLMDesktopAssistant.Utils.Language;

namespace LLMDesktopAssistant.Prompting.Context.Providers.Tools
{
	/// <summary>
	/// Accounts the tools section for what it costs the system prompt: the definitions of the visible tools plus the
	/// names it announces in the text.
	/// </summary>
	/// <remarks>
	/// A tool definition is sent as an entry of the tools array, not as prompt text, but the model reads it as part of
	/// the system prompt all the same. The definitions are therefore the section's items and are counted in its total:
	/// the system prompt is the text plus the tools, and the audit never treats them as a separate quantity.
	/// </remarks>
	[ChatService(typeof(IPromptSectionFootprintProvider<ToolsSectionState>))]
	public class ToolsFootprintProvider(
		IPromptSectionStateRenderer<ToolsSectionState> renderer,
		AddonFragments fragments) : IPromptSectionFootprintProvider<ToolsSectionState>
	{
		/// <inheritdoc/>
		public PromptSectionFootprint Account(ToolsSectionState state)
		{
			var textTotal = HeuristicTokenizer.Estimate(renderer.Render(state).Text);
			var names = state.HiddenNames.Sum(name => HeuristicTokenizer.Estimate(fragments.RenderNameLine(name)));
			var definitions = state.Items.Sum(item => HeuristicTokenizer.Estimate(fragments.RenderTool(item)));

			return new PromptSectionFootprint(textTotal + definitions, definitions, names, textTotal - names);
		}
	}
}
