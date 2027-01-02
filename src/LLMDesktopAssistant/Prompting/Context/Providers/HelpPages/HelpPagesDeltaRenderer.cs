using LLMDesktopAssistant.LLM.Services;

namespace LLMDesktopAssistant.Prompting.Context.Providers.HelpPages
{
	/// <summary>
	/// Delta renderer of the help pages section: projects the reported concerns into the
	/// 'help_pages_system_section_delta' template.
	/// </summary>
	[ChatService(typeof(IPromptSectionDeltaRenderer<HelpPagesSectionDelta>))]
	public class HelpPagesDeltaRenderer(
		ITemplateLibraryAccessor templates
	) : IPromptSectionDeltaRenderer<HelpPagesSectionDelta>
	{
		/// <inheritdoc/>
		public string Render(HelpPagesSectionDelta delta)
		{
			// When the section appears, the whole list is announced: the field-level reports
			// of the same delta would only duplicate it.
			bool appeared = delta.Appeared && delta.Items.Count > 0;

			return templates.GetTextTemplate("help_pages_system_section_delta").Render(new
			{
				lines = appeared
					? delta.Items.ToArray()
					: null,
				added = !appeared && delta.Added.Count > 0
					? delta.Added.ToArray()
					: null,
				removed = !appeared && delta.Removed.Count > 0
					? delta.Removed.ToArray()
					: null
			});
		}
	}
}
