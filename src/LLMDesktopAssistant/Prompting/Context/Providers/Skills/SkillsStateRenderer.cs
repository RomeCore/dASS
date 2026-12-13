using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Prompting.Context.AddonItems;

namespace LLMDesktopAssistant.Prompting.Context.Providers.Skills
{
	/// <summary>
	/// Renders the skills section state into a snapshot (text only).
	/// </summary>
	/// <remarks>
	/// Each skill is rendered by its own template and the section receives finished blocks: the per-item
	/// grammar lives in <c>skill_definition</c> alone, so the prompt token audit can price one skill without
	/// rendering the section around it.
	/// </remarks>
	[ChatService(typeof(IPromptSectionStateRenderer<SkillsSectionState>))]
	public class SkillsStateRenderer(
		ITemplateLibraryAccessor templates,
		AddonFragments fragments
	) : IPromptSectionStateRenderer<SkillsSectionState>
	{
		/// <inheritdoc/>
		public SystemPromptSnapshot Render(SkillsSectionState state)
		{
			return templates.GetTextTemplate("skills_system_section").Render(new
			{
				skills = state.Items.Count > 0
					? fragments.RenderSkills(state.Items)
					: null,
				hidden_skills = state.HiddenNames.Count > 0
					? fragments.RenderNameLines(state.HiddenNames)
					: null
			});
		}
	}
}
