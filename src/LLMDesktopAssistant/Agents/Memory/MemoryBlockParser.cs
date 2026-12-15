using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.Parsers;
using LLMDesktopAssistant.Addons.Parsers.Frontmatter;
using LLMDesktopAssistant.Agents.Settings;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.StructuredValues.Parameterization;

namespace LLMDesktopAssistant.Agents.Memory
{
	/// <summary>
	/// The parser for memory block addon files (<c>BLOCK.md</c>).
	/// </summary>
	[Service(typeof(IAddonFileParser<MemoryBlockInfo>))]
	public class MemoryBlockParser(IParameterSchemaParserManager paramsSchemaParser)
		: FrontmatterBasedAddonParser<MemoryBlockInfo, MemoryBlockChange>(paramsSchemaParser)
	{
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

		protected override void Populate(MemoryBlockInfo addon, AddonFrontmatterDocument frontmatter, ref AddonDiagnostic? diagnostic)
		{
			base.Populate(addon, frontmatter, ref diagnostic);

			if (frontmatter.TryRequest("mode", ref diagnostic, out MemoryBlockAttachmentMode mode))
				addon.Mode = mode;
			if (frontmatter.TryRequest("facts-enabled", ref diagnostic, out bool factsEnabled))
				addon.FactsEnabled = factsEnabled;
			if (frontmatter.TryRequest("logs-enabled", ref diagnostic, out bool logsEnabled))
				addon.LogsEnabled = logsEnabled;

			var embeddingModel = frontmatter.Get<string>("embedding-model");
			addon.EmbeddingModel = string.IsNullOrWhiteSpace(embeddingModel) ? null : embeddingModel.Trim();
		}

		protected override bool IsValidName(string name)
		{
			return MemoryBlockName.IsValidMemoryBlockName(name);
		}

		protected override string NormalizeName(string name)
		{
			return MemoryBlockName.ToValidMemoryBlockName(name);
		}
	}
}
