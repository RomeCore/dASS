namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// A chat data payload the Lua API recognizes and lets scripts list as an <c>additional_data</c> handle.
	/// </summary>
	/// <remarks>
	/// The kind lives on the payload rather than in a lookup table, so a restored payload still names its kind
	/// after a chat reload and the desktop-only payloads (a terminal) can declare one without the core seeing the type.
	/// </remarks>
	public interface ILuaAdditionalDataKind
	{
		/// <summary>
		/// Gets the kind string the <c>additional_data.kind</c> property reports.
		/// </summary>
		string LuaKind { get; }
	}
}
