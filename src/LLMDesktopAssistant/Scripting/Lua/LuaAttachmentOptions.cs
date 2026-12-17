using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Controls.Icons;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The parsing contract the append calls share: one argument table, keys checked against the call's allow-list,
	/// values read into typed members by the derived options.
	/// </summary>
	/// <remarks>
	/// Parsing is strict on purpose: an unknown key or a wrong value type is a script mistake, and a silent
	/// fallback would create something the author cannot find. Only the mechanics live here - the key sets differ
	/// per call, because a part is described by what a chip shows while a payload by where it is shown.
	/// </remarks>
	public abstract class LuaAttachmentOptions
	{
		/// <summary>
		/// Checks that the argument is a table and that every key is one the call accepts.
		/// </summary>
		/// <param name="value">The argument the script passed.</param>
		/// <param name="call">The Lua call being executed, for the error message.</param>
		/// <param name="allowedKeys">The keys this call accepts, in the order the error lists them.</param>
		/// <param name="expectation">What the call expects instead of a table, for the error message.</param>
		/// <returns>The table, ready to be read.</returns>
		/// <exception cref="LuaRuntimeException">The argument is not a table or carries a key outside the allow-list.</exception>
		protected static LuaTable OpenTable(LuaValue value, string call, string[] allowedKeys, string expectation)
		{
			if (value.Type != LuaType.Table)
				throw new LuaRuntimeException($"{call}: {expectation}");

			var table = value.AsTableUnsafe();
			foreach (var (key, _) in table)
			{
				if (key.Type != LuaType.String)
					throw new LuaRuntimeException(
						$"{call}: keys must be strings. Expected one of: {string.Join(", ", allowedKeys)}.");

				var name = key.AsStringUnsafe();
				if (!allowedKeys.Contains(name))
					throw new LuaRuntimeException(
						$"{call}: '{name}' is unknown. Expected one of: {string.Join(", ", allowedKeys)}.");
			}

			return table;
		}

		/// <summary>
		/// Resolves an icon name against the icon catalogue, dropping a name the catalogue cannot render.
		/// </summary>
		protected static VisualIconKind? ReadIcon(string? icon)
		{
			if (string.IsNullOrWhiteSpace(icon))
				return null;

			try
			{
				var kind = VisualIconKind.Parse(icon);
				return VisualIconDataHandler.Resolve(kind).IsOk ? kind : null;
			}
			catch
			{
				return null;
			}
		}
	}
}
