using AsyncLua.Values;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// An additional-data payload the Lua API exposes through the <c>additional_data.payload</c> property.
	/// </summary>
	/// <remarks>
	/// The payload is the live object behind an entry: a <c>uicontrol</c> handle, a <c>terminal</c> handle or a
	/// custom value. The setter lets the host seed the handle when it already has it; the getter creates and caches
	/// one when the entry was restored without a handle.
	/// </remarks>
	public interface ILuaAdditionalDataPayload
	{
		/// <summary>
		/// Gets or sets the Lua value the <c>additional_data.payload</c> property reads.
		/// </summary>
		LuaValue Payload { get; set; }
	}
}
