using LLMDesktopAssistant.Addons;

namespace LLMDesktopAssistant.Help
{
	/// <summary>
	/// The per-page change object of a help page.
	/// </summary>
	/// <remarks>
	/// Help pages carry no per-chat configuration: a page is either readable or broken, and an empty change object is
	/// what the addon set machinery needs to resolve the pages of a chat without inventing settings for them.
	/// </remarks>
	public class HelpPageChange : AddonChangeBase
	{
	}
}
