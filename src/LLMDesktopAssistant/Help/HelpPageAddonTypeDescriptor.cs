using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Help
{
	/// <summary>
	/// The addon type descriptor that registers the help page addon type ('help') in the addon system.
	/// </summary>
	[AddonTypeDescriptor]
	public class HelpPageAddonTypeDescriptor : IAddonTypeDescriptor
	{
		public string Type => "help";

		public AddonKind Kind => AddonKind.Help;

		public Type ClrType => typeof(HelpPageInfo);

		public bool UseDefaultDiagnosticFactory => true;

		public bool UseDefaultSearchService => true;

		public LocaleKeyBase NameKey => Locale.GetKey("addon.type.help.name");

		public LocaleKeyBase? DescriptionKey => Locale.GetKey("addon.type.help.description");
	}
}
