namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The services a Lua call reads the ambient state from.
	/// </summary>
	/// <remarks>
	/// <see cref="ScriptKey"/> is set only while a script body is being loaded, so a namespace read can be attributed
	/// to the chunk that actually made it. A callback a script registered carries the context of its own load, which
	/// is what keeps one script's callback from being blamed on whoever happens to be loading at that moment.
	/// </remarks>
	public class LuaAmbientContext
	{
		public required LuaService Lua { get; init; }

		public required IServiceProvider Services { get; init; }

		/// <summary>
		/// The key of the script whose body is running, or <see langword="null"/> outside a load.
		/// </summary>
		public string? ScriptKey { get; init; }
	}
}
