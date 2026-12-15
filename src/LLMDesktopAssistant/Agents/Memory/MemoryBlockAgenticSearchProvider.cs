using System.Text;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.Search;
using LLMDesktopAssistant.LLM.Services;

namespace LLMDesktopAssistant.Agents.Memory
{
	/// <summary>
	/// The addon tools provider for memory blocks available to the agent.
	/// </summary>
	[ChatService(typeof(IAddonAgenticSearchProvider))]
	public class MemoryBlockAgenticSearchProvider(
		IAddonSetCollector<MemoryBlockInfo> collector,
		IAddonSearchService<MemoryBlockInfo> searchService)
		: AddonAgenticSearchProvider<MemoryBlockInfo>(collector, searchService)
	{
		/// <inheritdoc/>
		public override AddonKind Kind => AddonKind.MemoryBlock;

		/// <inheritdoc/>
		public override string Title => "Memory blocks";

		/// <inheritdoc/>
		public override string UsageHint => "load the contract with `addon-use(\"memory/<name>\")`";

		/// <inheritdoc/>
		protected override void AppendAddon(StringBuilder builder, MemoryBlockInfo addon, AddonSearchDetailLevel level)
		{
			AddonSearchFormatting.AppendItem(builder, level, addon.Name, addon.Description);

			if (level is AddonSearchDetailLevel.Default)
				return;

			var access = (addon.AllowsReading(), addon.AllowsWriting()) switch
			{
				(true, true) => "read-write",
				(true, false) => "read-only",
				(false, true) => "write-only",
				_ => "none"
			};
			var types = (addon.FactsEnabled, addon.LogsEnabled) switch
			{
				(true, true) => "facts,logs",
				(true, false) => "facts",
				(false, true) => "logs",
				_ => "none"
			};

			builder.Append("  - access: ").AppendLine(access);
			builder.Append("  - types: ").AppendLine(types);
			AddonSearchFormatting.AppendMetadata(builder, addon.Tags, addon.SourcePack?.Name, addon.Path);
		}
	}
}
