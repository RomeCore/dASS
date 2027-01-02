using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.Help;
using LLMDesktopAssistant.LLM.Services;

namespace LLMDesktopAssistant.Prompting.Context.Providers.HelpPages
{
	/// <summary>
	/// Captures the help pages section state: the paths of every valid help page the chat can see.
	/// </summary>
	/// <remarks>
	/// A page exists in several locales and possibly in several packs; the section lists one entry per
	/// page path, because the path is the key <c>addon-info</c> is called with.
	/// </remarks>
	[ChatService(typeof(IPromptSectionStateProvider<HelpPagesSectionState>))]
	public class HelpPagesStateProvider(
		IAddonSetCollector<HelpPageInfo> helpPageCollector
	) : IPromptSectionStateProvider<HelpPagesSectionState>
	{
		/// <inheritdoc/>
		public Task<HelpPagesSectionState?> CaptureStateAsync(ChatAgentDescriptor agent,
			CancellationToken cancellationToken = default)
		{
			var pages = helpPageCollector.GetAddonsForChat()
				.Select(page => page.Name)
				.Where(name => !string.IsNullOrWhiteSpace(name))
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
				.ThenBy(name => name, StringComparer.Ordinal)
				.ToList();

			return Task.FromResult<HelpPagesSectionState?>(new HelpPagesSectionState
			{
				Pages = pages
			});
		}
	}
}
