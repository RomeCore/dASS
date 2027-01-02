using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Prompting.Context.Providers.HelpPages
{
	/// <summary>
	/// Provides the help pages section. It is switchable per agent, because the page list can be long.
	/// </summary>
	[ChatService(typeof(PromptContextNativeProvider))]
	public class HelpPagesSectionProvider : PromptContextNativeProvider
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="HelpPagesSectionProvider"/> class.
		/// </summary>
		public HelpPagesSectionProvider(IServiceProvider services)
		{
			AddContext(new PromptContextInfo
			{
				Name = "help-pages",
				Order = 110,
				Variability = PromptSectionVariability.Rare,
				Description = "The paths of the help pages available to the chat, without descriptions: " +
					"the documentation of dASS itself, which the agent reads by a path through `addon-info`.",
				NameKey = Locale.GetKey("prompt.context.name.help-pages"),
				DescriptionKey = Locale.GetKey("prompt.context.description.help-pages"),
				IsFixed = false,
				Provider = new HelpPagesSection(services)
			});
		}
	}
}
