using LLMDesktopAssistant.LLM.Services;

namespace LLMDesktopAssistant.Prompting.Context.Providers.HelpPages
{
	/// <summary>
	/// Renders the help pages section state into a snapshot: the page paths, one per line, without descriptions.
	/// </summary>
	[ChatService(typeof(IPromptSectionStateRenderer<HelpPagesSectionState>))]
	public class HelpPagesStateRenderer(
		ITemplateLibraryAccessor templates
	) : IPromptSectionStateRenderer<HelpPagesSectionState>
	{
		/// <inheritdoc/>
		public SystemPromptSnapshot Render(HelpPagesSectionState state)
		{
			return templates.GetTextTemplate("help_pages_system_section").Render(new
			{
				lines = state.Pages.Count > 0
					? state.Pages.ToArray()
					: null
			});
		}
	}
}
