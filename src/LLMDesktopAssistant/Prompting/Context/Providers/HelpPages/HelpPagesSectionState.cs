namespace LLMDesktopAssistant.Prompting.Context.Providers.HelpPages
{
	/// <summary>
	/// The state of the help pages section: the page paths a page can be read by through <c>addon-info</c>.
	/// </summary>
	public class HelpPagesSectionState : PromptSectionStateBase
	{
		/// <summary>
		/// The sorted help page paths available to the chat.
		/// </summary>
		public List<string> Pages { get; set; } = [];
	}
}
