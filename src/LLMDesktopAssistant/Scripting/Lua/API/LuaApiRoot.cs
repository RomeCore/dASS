using AsyncLua.Values;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API root namespace <c>dass.*</c>.
	/// Provides application-level utilities: version, help, working directory.
	/// </summary>
	[LuaApi(chatScoped: true)]
	public class LuaApiRoot : LuaApiBase
	{
		public override string? Namespace => "dass";

		public override string? Manuals => $"""
			--- dass - application-level utilities

			Provides version info, help system, and working directory.

			FUNCTIONS:

			--- dass.version()
			  Returns the application version string.
			  Returns: string - e.g. "1.0.0"

			--- dass.working_dir()
			  Returns the current chat's working directory (absolute path).
			  Returns: string - e.g. "{Directories.DefaultWorkingDirectory}"

			EXAMPLES:

			  print(dass.version())        -- "1.0.0"
			  print(manuals(dass))         -- manuals are read per namespace, not in one dump
			""";

		private readonly IWorkingDirectoryAccessService _fileAccess;
		private static readonly string _version = App.Version.ToString();

		public LuaApiRoot(IWorkingDirectoryAccessService fileAccess)
		{
			_fileAccess = fileAccess;
		}

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["version"] = new LuaCallbackFunction((ctx, args) =>
				new LuaTuple(new LuaString(_version)));

			ns["working_dir"] = new LuaCallbackFunction((ctx, args) =>
				new LuaTuple(new LuaString(_fileAccess.GetWorkingDirectory())));

			return null;
		}
	}
}
