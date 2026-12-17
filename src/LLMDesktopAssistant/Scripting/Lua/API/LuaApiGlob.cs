using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils.Files;
using LLMDesktopAssistant.Utils.Patterns;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for glob patterns over text and paths: <c>glob.*</c>. Pure: it never touches the file
	/// system and never resolves the working directory. <c>fs.glob</c> is the one that walks.
	/// </summary>
	[LuaApi(chatScoped: false)]
	public class LuaApiGlob : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "glob";

		/// <inheritdoc/>
		public override string Description => "Glob pattern matching for text and paths without touching the filesystem.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.glob");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.glob.description");

		/// <inheritdoc/>
		public override string? Namespace => "glob";

		/// <inheritdoc/>
		public override string? Manuals => """
			--- glob - glob pattern matching API

			Matches text and paths against glob patterns. Nothing is read from the file system and
			no path is resolved against the working directory - use fs.glob() for the files themselves.

			Syntax: * (any run of characters), ? (one character), [...] (character class),
			{a,b} (alternatives). A path pattern also understands ** (zero or more whole segments);
			a flat text pattern rejects it.

			FUNCTIONS:

			--- glob.test(pattern, input, [flags])
			  Full-string match of a flat text: a name, an id, a mime type.
			  '*' and '?' cross every character here, separators included.
			  Parameters:
			    - pattern: string - glob pattern
			    - input: string - text to test
			    - flags: string (optional) - "i" ignore case, "t" enable the terminal ':*' operator
			  Returns: boolean

			--- glob.test_path(pattern, path, [flags])
			  Matches a path against a path pattern without walking anything.
			  Both '/' and '\' separate segments; '.' and '..' are folded lexically.
			  Matching starts at the first segment, so a relative pattern matches relative paths
			  and an absolute pattern matches absolute ones.
			  Parameters:
			    - pattern: string - glob pattern, e.g. "src/**/*.cs"
			    - path: string - path to test, e.g. "src/a/b.cs"
			    - flags: string (optional) - "i" ignore case
			  Returns: boolean

			EXAMPLES:

			  print(glob.test("*.md", "README.md"))               -- true
			  print(glob.test("*.MD", "README.md"))               -- false
			  print(glob.test("*.MD", "README.md", "i"))          -- true
			  print(glob.test_path("src/**/*.cs", "src/a/b.cs"))  -- true
			  print(glob.test_path("src/**/*.cs", "lib/a.cs"))    -- false

			  -- A pattern the dialect does not cover raises instead of matching nothing
			  local ok, err = pcall(glob.test, "a**b", "ab")   -- false, "'**' is not supported"
			""";

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["test"] = new LuaCallbackFunction(Test);
			ns["test_path"] = new LuaCallbackFunction(TestPath);
			return null;
		}

		private static LuaValue[] Test(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "glob.test", "pattern", "input", "[flags]");
			var pattern = args.Require<string>(0);
			var input = args.Require<string>(1);
			var options = ParseFlags(args, 2, allowArgumentTail: true);

			try
			{
				var compiled = GlobTextPattern.Parse(pattern, options);
				return [LuaValue.FromBoolean(compiled.Matches(input))];
			}
			catch (GlobException exception)
			{
				throw new LuaRuntimeException(exception.Message);
			}
		}

		private static LuaValue[] TestPath(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "glob.test_path", "pattern", "path", "[flags]");
			var pattern = args.Require<string>(0);
			var path = args.Require<string>(1);
			var options = ParseFlags(args, 2, allowArgumentTail: false);

			try
			{
				var compiled = GlobPattern.Parse(pattern, options);
				return [LuaValue.FromBoolean(GlobPathMatcher.Matches(compiled, path))];
			}
			catch (GlobException exception)
			{
				throw new LuaRuntimeException(exception.Message);
			}
		}

		private static GlobOptions ParseFlags(LuaApiArgs args, int index, bool allowArgumentTail)
		{
			var value = args[index];
			if (value.IsNil)
				return GlobOptions.None;

			if (!value.TryRead(out string flags))
				throw args.Error($"argument {index + 1} (flags) must be a string or nil.");

			var options = GlobOptions.None;

			foreach (var flag in flags)
			{
				options |= flag switch
				{
					'i' => GlobOptions.IgnoreCase,
					't' when allowArgumentTail => GlobOptions.ArgumentTail,
					_ => throw args.Error($"unknown flag '{flag}'."),
				};
			}

			return options;
		}
	}
}
