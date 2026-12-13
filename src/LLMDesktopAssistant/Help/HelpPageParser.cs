using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.Parsers;
using LLMDesktopAssistant.Addons.Parsers.Frontmatter;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.StructuredValues.Parameterization;

namespace LLMDesktopAssistant.Help
{
	/// <summary>
	/// The parser for help page addon files: plain markdown, with optional frontmatter, whose location under the
	/// pack's <c>help/</c> folder is its page path.
	/// </summary>
	/// <remarks>
	/// Frontmatter is optional and only contributes metadata the common machinery already understands: 'order',
	/// 'tags', 'display-name' and 'description'. The name is deliberately not taken from the document - the folder
	/// tree is the help tree, so 'help/chat/agents.md' stays the page 'chat/agents' whatever its heading says, and
	/// the heading only becomes the title the tree shows. The description is what the addon catalogue ranks and
	/// shows, so a page without a frontmatter description falls back to an empty one.
	/// </remarks>
	[Service(typeof(IAddonFileParser<HelpPageInfo>))]
	public class HelpPageParser(IParameterSchemaParserManager paramsSchemaParser)
		: FrontmatterBasedAddonParser<HelpPageInfo, HelpPageChange>(paramsSchemaParser)
	{
		/// <inheritdoc/>
		protected override AddonParserDescriptor GetDescriptorFor(string content, AddonPathInfo fileInfo)
		{
			return new AddonParserDescriptor
			{
				FrontmatterStart = "---",
				FrontmatterEnd = "---",
				RequiresFrontmatter = false,
				UseMarkdownFallback = false
			};
		}

		/// <inheritdoc/>
		protected override string GetFallbackName(AddonPathInfo fileInfo)
			=> HelpPagePath.GetPageName(fileInfo.Path, fileInfo.SourcePack);

		/// <inheritdoc/>
		protected override void Populate(HelpPageInfo addon, AddonFrontmatterDocument frontmatter,
			ref AddonDiagnostic? diagnostic)
		{
			base.Populate(addon, frontmatter, ref diagnostic);

			if (frontmatter.TryRequest("locale", ref diagnostic, out string locale) && !string.IsNullOrWhiteSpace(locale))
				addon.Locale = locale.Trim();
		}
	}
}
