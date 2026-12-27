namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The host an attachable payload is being appended to, which decides the surfaces it can appear on.
	/// </summary>
	public enum LuaAttachmentHostKind
	{
		/// <summary>
		/// The chat itself: the rail, the tabs and the overlay window.
		/// </summary>
		Chat,

		/// <summary>
		/// A chat tool call with a card: the header strip and the body.
		/// </summary>
		ChatToolCall,

		/// <summary>
		/// A nested script tool call with no card: payloads are collected but never rendered.
		/// </summary>
		HeadlessToolCall,

		/// <summary>
		/// A chat message: parts and body payloads only.
		/// </summary>
		Message,

		/// <summary>
		/// The chat input (draft or edit buffer): parts and custom values only, no surfaces or live handles.
		/// </summary>
		Input,
	}
}
