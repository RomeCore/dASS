namespace LLMDesktopAssistant.Prompting.Context.Providers.HelpPages
{
	/// <summary>
	/// The help pages section: gives the agent the paths of the help pages it can read through <c>addon-info</c>.
	/// </summary>
	public class HelpPagesSection(IServiceProvider services)
		: PromptAnchoredSectionBase<HelpPagesSectionState, HelpPagesSectionDelta>(services)
	{
		/// <inheritdoc/>
		public override string Discriminator => "help-pages";
	}
}
