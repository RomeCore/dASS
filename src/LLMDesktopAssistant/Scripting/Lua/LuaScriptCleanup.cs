namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The cleanup handlers a Lua script hands back when its body finishes: one for a partial update, one for a
	/// disable. A script that returns a single function fills both roles.
	/// </summary>
	/// <remarks>
	/// The boolean argument says which role is running: <see langword="false"/> for a before-update call,
	/// <see langword="true"/> for a before-disable one. A script that returns nothing gives the platform nothing
	/// to call, so whatever it registered stays alive until the chat closes - that is why the contract asks
	/// authors to load under <c>pcall</c> and to return a handler.
	/// </remarks>
	public sealed class LuaScriptCleanup
	{
		/// <summary>
		/// The handler to call before the script is replaced by another version of itself.
		/// </summary>
		public Action<bool>? BeforeUpdate { get; }

		/// <summary>
		/// The handler to call before the script is removed from the state.
		/// </summary>
		public Action<bool>? BeforeDisable { get; }

		public LuaScriptCleanup()
		{
			BeforeUpdate = null;
			BeforeDisable = null;
		}

		public LuaScriptCleanup(Action beforeReload)
		{
			BeforeUpdate = _ => beforeReload();
			BeforeDisable = _ => beforeReload();
		}

		public LuaScriptCleanup(Action<bool> beforeReload)
		{
			BeforeUpdate = beforeReload;
			BeforeDisable = beforeReload;
		}

		public LuaScriptCleanup(Action? beforeUpdate = null, Action? beforeDisable = null)
		{
			BeforeUpdate = beforeUpdate is not null ? _ => beforeUpdate() : null;
			BeforeDisable = beforeDisable is not null ? _ => beforeDisable() : null;
		}

		public LuaScriptCleanup(Action<bool>? beforeUpdate = null, Action<bool>? beforeDisable = null)
		{
			BeforeUpdate = beforeUpdate;
			BeforeDisable = beforeDisable;
		}

		/// <summary>
		/// Converts a handler that ignores the role, which keeps a native API part returning a plain action.
		/// </summary>
		public static implicit operator LuaScriptCleanup?(Action? handler) =>
			handler is null ? null : new LuaScriptCleanup(_ => handler(), _ => handler());
	}
}
