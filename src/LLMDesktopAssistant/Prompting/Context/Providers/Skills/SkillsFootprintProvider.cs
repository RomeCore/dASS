using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Prompting.Context.AddonItems;
using LLMDesktopAssistant.Prompting.Footprints;

namespace LLMDesktopAssistant.Prompting.Context.Providers.Skills
{
	/// <summary>
	/// Splits the skills section into its item renders, its announced name lines and its wrapper.
	/// </summary>
	/// <remarks>
	/// The fragments the section renders are produced by <see cref="AddonFragments"/>, so the numbers and the text
	/// the model reads come from the same place: a template edit moves both.
	/// </remarks>
	[ChatService(typeof(IPromptSectionFootprintProvider<SkillsSectionState>))]
	public class SkillsFootprintProvider(
		IPromptSectionStateRenderer<SkillsSectionState> renderer,
		AddonFragments fragments) : IPromptSectionFootprintProvider<SkillsSectionState>
	{
		/// <inheritdoc/>
		public PromptSectionFootprint Account(SkillsSectionState state) =>
			PromptSectionFootprint.Compute(
				renderer.Render(state).Text,
				fragments.RenderSkills(state.Items),
				fragments.RenderNameLines(state.HiddenNames));
	}
}
