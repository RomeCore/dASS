using AsyncLua.Values;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API root namespace <c>dass.*</c>.
	/// Provides application-level utilities: version.
	/// </summary>
	[LuaApi(chatScoped: false)]
	public class LuaApiRoot : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "dass";

		/// <inheritdoc/>
		public override bool IsFixed => true;

		/// <inheritdoc/>
		public override string Description => "Application-level utilities: the application version and the current chat's working directory.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.dass");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.dass.description");

		/// <inheritdoc/>
		public override string? Namespace => "dass";

		/// <inheritdoc/>
		public override string? Manuals => $"""
			--- dass - application-level utilities

			Provides version info, help system, and working directory.

			FUNCTIONS:

			--- dass.version()
			  Returns the application version string.
			  Returns: string - e.g. "1.0.0"

			EXAMPLES:

			  print(dass.version())        -- "1.0.0"
			  print(manuals(dass))         -- manuals are read per namespace, not in one dump
			""";

		private static readonly string _version = App.Version.ToString();

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["version"] = new LuaCallbackFunction((ctx, args) =>
				new LuaTuple(new LuaString(_version)));

			return null;
		}
	}
}
