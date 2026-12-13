using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Services;

namespace LLMDesktopAssistant.Help
{
	/// <summary>
	/// The chat-level collector of help pages: every valid page the chat can see, with no configuration.
	/// </summary>
	/// <remarks>
	/// The kind defines neither a chat nor an agent target, so its configured set is the available set without the
	/// pages that failed to parse: a help page is not something a user switches on or off, and it cannot be tuned
	/// per agent.
	/// </remarks>
	[ChatService(typeof(IAddonSetCollector<HelpPageInfo>))]
	public class HelpPageSetCollector(IServiceProvider services)
		: AddonSetCollectorBase<HelpPageInfo, HelpPageChange>(services)
	{
	}

	/// <summary>
	/// The application-level collector of help pages: the built-in pages plus the pages of the packs every chat sees.
	/// </summary>
	/// <remarks>
	/// The application help viewer is not bound to a chat, so it cannot read the chat collector; the pages it shows
	/// are resolved from the application pack set, the same way <see cref="HelpPageSetCollector"/> resolves them
	/// from the chat one.
	/// </remarks>
	[Service(typeof(IAddonSetCollector<HelpPageInfo>))]
	public class AppHelpPageSetCollector(IServiceProvider services)
		: AddonSetCollectorBase<HelpPageInfo, HelpPageChange>(services)
	{
	}
}
