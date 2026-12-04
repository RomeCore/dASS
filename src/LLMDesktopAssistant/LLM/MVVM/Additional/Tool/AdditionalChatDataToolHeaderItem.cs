using LLMDesktopAssistant.LLM.MVVM.Additional.Chat;

namespace LLMDesktopAssistant.LLM.MVVM.Additional.Tool
{
	/// <summary>
	/// The envelope that places a payload in the tool call's header strip.
	/// </summary>
	/// <remarks>
	/// The strip has no background or accent of its own: the payload is the whole row, and the envelope
	/// carries nothing beyond the placement.
	/// </remarks>
	public sealed class AdditionalChatDataToolHeaderItem : AdditionalChatDataItemBase
	{
	}
}
