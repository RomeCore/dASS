using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Agents.Memory
{
	/// <summary>
	/// The addon type descriptor that registers the memory block addon type ('memory') in the addon system.
	/// </summary>
	[AddonTypeDescriptor]
	public class MemoryBlockAddonTypeDescriptor : IAddonTypeDescriptor
	{
		public string Type => "memory";

		public AddonKind Kind => AddonKind.MemoryBlock;

		public Type ClrType => typeof(MemoryBlockInfo);

		public bool UseDefaultDiagnosticFactory => true;

		public bool UseDefaultSearchService => true;

		public LocaleKeyBase NameKey => Locale.GetKey("addon.type.memory.name");

		public LocaleKeyBase? DescriptionKey => Locale.GetKey("addon.type.memory.description");
	}
}
