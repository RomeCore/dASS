using System.Text;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.Search;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Settings.Application;

namespace LLMDesktopAssistant.Help
{
	/// <summary>
	/// The addon tools provider for help pages: the page path and its description in the list, the common addon
	/// metadata in the detailed mode, and the document itself when a single page is inspected.
	/// </summary>
	/// <remarks>
	/// The pages are a chat-level concern, so the provider resolves the chat set instead of an agent set: there is
	/// no per-agent help configuration to apply. The body is served by <c>addon-info</c> because a page exists for
	/// the text it carries - a name and a description alone would tell the model nothing it can use.
	/// </remarks>
	[ChatService(typeof(IAddonAgenticSearchProvider))]
	public class HelpPageAgenticSearchProvider(
		IAddonSetCollector<HelpPageInfo> collector,
		IAddonSearchService<HelpPageInfo> searchService)
		: AddonAgenticSearchProvider<HelpPageInfo>(collector, searchService)
	{
		/// <inheritdoc/>
		public override AddonKind Kind => AddonKind.Help;

		/// <inheritdoc/>
		public override string Title => "Help pages";

		/// <inheritdoc/>
		public override string UsageHint => "read with `addon-info` by page path";

		/// <summary>
		/// Resolves one entry per page: the language variant the viewer would show, so the agent reads what the user
		/// reads instead of seeing every translation as a page of its own.
		/// </summary>
		protected override IEnumerable<HelpPageInfo> GetCandidates(ChatAgentDescriptor? agent)
		{
			var locale = ApplicationStartupSettingsAccessor.Current.Language ?? string.Empty;

			foreach (var variants in Collector.GetAddonsForChat()
				.GroupBy(page => $"{page.ScopeKey}|{page.PagePath}", StringComparer.Ordinal))
			{
				yield return variants.FirstOrDefault(page => string.Equals(page.Locale, locale, StringComparison.OrdinalIgnoreCase))
					?? variants.FirstOrDefault(page => page.Locale.Length == 0)
					?? variants.First();
			}
		}

		/// <inheritdoc/>
		protected override void AppendAddon(StringBuilder builder, HelpPageInfo page, AddonSearchDetailLevel level)
		{
			AddonSearchFormatting.AppendItem(builder, level, page.PagePath, page.Description);

			if (level is AddonSearchDetailLevel.Default)
				return;

			AddonSearchFormatting.AppendMetadata(builder, page.Tags, page.SourcePack?.Name, page.Path);

			if (level is AddonSearchDetailLevel.Precise && !string.IsNullOrWhiteSpace(page.Body))
			{
				builder.AppendLine();
				builder.AppendLine(page.Body.Trim());
			}
		}
	}
}
