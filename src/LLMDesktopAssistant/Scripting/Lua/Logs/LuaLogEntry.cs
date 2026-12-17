using AsyncLua.Values;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Scripting.Lua.Logs
{
	/// <summary>
	/// Renders a buffered log event into the table the Lua side documents.
	/// </summary>
	public static class LuaLogEntry
	{
		/// <summary>
		/// Builds the <c>{ seq, timestamp, level, message, template, properties, exception }</c> table.
		/// </summary>
		public static LuaTable ToLua(this RenderedLogEvent entry)
		{
			var properties = new LuaTable();
			foreach (var (key, value) in entry.Properties)
				properties[key] = new LuaValue(value);

			return new LuaTable
			{
				["seq"] = new LuaValue(entry.Sequence),
				["timestamp"] = new LuaValue(entry.Timestamp.ToUnixTimeMilliseconds() / 1000.0),
				["level"] = new LuaValue(LuaLogLevels.Name(entry.Level)),
				["message"] = new LuaValue(entry.Rendered),
				["template"] = new LuaValue(entry.Template),
				["properties"] = properties,
				["exception"] = entry.Exception is { } exception ? new LuaValue(exception.ToString()) : LuaValue.Nil,
			};
		}
	}
}
