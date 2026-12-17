using System.Security.Cryptography;
using System.Text;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Scripting.Lua.Store;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for persistent keyed storage: <c>store.*</c>.
	/// </summary>
	/// <remarks>
	/// Four stores share one method set and differ only in lifetime and backend:
	/// <c>session</c> (chat memory), <c>appsession</c> (application memory), <c>chat</c> (chat database)
	/// and <c>file</c> (one JSON file per store). <c>workdir</c> and <c>user</c> are named-file shortcuts.
	/// </remarks>
	[LuaApi(chatScoped: true)]
	public class LuaApiStore(
		LuaSessionStoreService sessionStore,
		LuaChatStoreService chatStore,
		LuaStoreRegistry registry,
		IWorkingDirectoryAccessService workingDirectory) : LuaApiBase
	{
		private const string DefaultStoreName = "shared";
		private const string WorkdirStoreRoot = "store";
		private const string UserStoreRoot = "store";

		/// <inheritdoc/>
		public override string Name => "store";

		/// <inheritdoc/>
		public override string Description => "Persistent keyed stores in chat memory, the application, the chat database or JSON files.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.store");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.store.description");

		/// <inheritdoc />
		public override string? Namespace => "store";

		/// <inheritdoc />
		public override string? Manuals => """
			--- store - persistent keyed storage

			Four stores, one method set, different lifetime:
			  store.session      - in memory, per chat; survives Lua script reloads, dies with the chat
			  store.appsession   - in memory, shared by ALL open chats; dies when the application exits
			  store.chat         - persisted in the chat database, follows the chat
			  store.file(path)   - one JSON file; the SAME store instance is returned for the same path
			  store.workdir([name]) - shortcut for <working directory>/.llmassist/store/<name>.json
			  store.user([name])    - shortcut for %LOCALAPPDATA%\.llmassist\store\<name>.json

			The default name for store.workdir and store.user is "shared", so store.workdir and
			store.workdir("shared") are the same store. Names are file names; anything outside
			[A-Za-z0-9._-] is percent-encoded.

			VALUES may be anything: numbers, strings, booleans, tables - store.set("hp", 100) is fine.

			VALUES GO BY REFERENCE:
			  the store holds YOUR value, not a copy of it.
				local t = {}; store.set("k", t); t.x = 1   -- visible through store.get("k")
				store.set("a", t); store.set("b", t)       -- "a" and "b" are the same table
			  Copy explicitly when you want one: store.copy(src, dst), table.clone(v),
			  table.deep_clone(v). This is what lets a store keep something that cannot be copied at
			  all, such as a database handle or a live terminal.

			METHODS (every store):
			  get(key)                      -> value or nil
			  get_or_add(key, [default={}]) -> the value, writing the default when the key is missing
			  set(key, value)               -> nil; set(key, nil) removes the key
			  remove(key)                   -> boolean (was the key there)
			  contains(key)                 -> boolean
			  keys([prefix])                -> array of strings, sorted alphabetically
			  size()                        -> number of keys
			  clear()                       -> nil
			  move(old, new)                -> boolean; silent overwrite, keeps the value identity
			  copy(src, dst)                -> boolean; silent overwrite, copies as a deep clone
			  save()                        -> rewrites the whole store; needed after mutating a value
			                                   obtained from get() in place. No-op for session stores.
			  reload()                      -> re-reads the backend, DISCARDING unsaved in-memory changes
			  path                          -> absolute file path for store.file, nil otherwise
			  import(path)                  -> true, count; merges a JSON object over the existing keys
			  export(path)                  -> true, count; writes every key as a JSON object

			Paths in store.file/import/export are relative to the working directory unless absolute.
			Missing directories are created. Every change is written immediately, except the in-place
			mutation case above.

			PERSISTED STORES (store.chat and store.file) write a lossy snapshot on every change:
			  tables, strings, numbers and booleans survive as they are.
			  a LUA FUNCTION survives as bytecode and comes back callable, without its upvalues: a
			  captured local reads as nil, globals (dass.*, your namespaces) resolve at call time.
			  everything else that is not data is DROPPED with a warning naming its path - a C# callback,
			  a userdata, a task, a metatable, a non-string key. Functions nested in tables survive; the
			  live value keeps the dropped ones until the store is reloaded.
			  a cyclic table, or nesting deeper than 200 levels, raises an error at write time.
			  An in-memory store never inspects the value, so it accepts all of the above.
			  store.import() does NOT revive (the file belongs to someone else), store.export() writes the
			  marker verbatim - so export -> import leaves a function as a string.

			ERRORS: a store never guesses. A malformed JSON file is renamed to <name>.<timestamp>.broken,
			the store starts empty and the reason is logged. import() raises an error instead and leaves
			the source file untouched.

			EXAMPLES:

			  -- A counter that survives script reloads, per chat, living in a running application
			  local hp = store.session.get_or_add("hp", 100)
			  hp = hp - 10
			  store.session.set("hp", hp)

			  -- Shared between chats, gone after restart
			  store.appsession.get_or_add("last_agent", "default")

			  -- Follows the chat
			  store.chat.set("draft", { title = "Untitled", tags = { "a", "b" } })

			  -- A file in the working directory
			  local s = store.file(".llmassist/notes.json")
			  s.set("intro", "hello")
			  for _, key in ipairs(s.keys()) do print(key) end

			  -- Named stores
			  store.workdir("dnd").set("character1", { name = "Tav", level = 3 })
			  store.user("global").set("theme", "dark")

			  -- A handler that outlives the script, the chat and the application restart
			  local s = store.file(".llmassist/handlers.json")
			  s.set("tag", function(text) return "[" .. tostring(text) .. "]" end)
			  -- after a restart s.get("tag") is callable again; anything it closed over is nil
			  s.get("tag")("hello")   -- "[hello]"
			""";

		/// <inheritdoc />
		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["session"] = CreateStoreTable(sessionStore.Session);
			ns["appsession"] = CreateStoreTable(registry.AppSession);
			ns["chat"] = CreateStoreTable(chatStore.GetStore());
			ns["file"] = new LuaCallbackFunction(File);
			ns["workdir"] = CreateNamedStoreTable("store.workdir", ResolveWorkdirStore);
			ns["user"] = CreateNamedStoreTable("store.user", ResolveUserStore);
			return null;
		}

		private LuaValue[] File(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "store.file", "path");
			return [CreateStoreTable(registry.GetFileStore(ResolveDataPath(args)))];
		}

		private LuaStore ResolveWorkdirStore(string name)
		{
			var directory = Path.Combine(workingDirectory.GetFullPath(string.Empty), Directories.WorkingHome, WorkdirStoreRoot);
			return registry.GetFileStore(Path.Combine(directory, EncodeStoreName("store.workdir", name) + ".json"));
		}

		private LuaStore ResolveUserStore(string name)
		{
			var directory = Path.Combine(Directories.LocalAppData, UserStoreRoot);
			return registry.GetFileStore(Path.Combine(directory, EncodeStoreName("store.user", name) + ".json"));
		}

		private LuaTable CreateNamedStoreTable(string function, Func<string, LuaStore> factory)
		{
			var table = CreateStoreTable(factory(DefaultStoreName));

			var metatable = new LuaTable();
			metatable.Set(LuaMetatableEvent.Call, new LuaCallbackFunction((ctx, rawArgs) =>
			{
				var args = new LuaApiArgs(rawArgs, function, "[store]", "[name]");
				var name = args.Optional(1, DefaultStoreName);

				return [CreateNamedStoreTable(function, factory, name)];
			}));

			table.Metatable = metatable;
			return table;
		}

		private LuaTable CreateNamedStoreTable(string function, Func<string, LuaStore> factory, string name)
		{
			var table = CreateStoreTable(factory(name));

			var metatable = new LuaTable();
			metatable.Set(LuaMetatableEvent.Call, new LuaCallbackFunction((ctx, rawArgs) =>
			{
				var args = new LuaApiArgs(rawArgs, function, "[store]", "[name]");
				var next = args.Optional(1, DefaultStoreName);

				return [CreateNamedStoreTable(function, factory, next)];
			}));

			table.Metatable = metatable;
			return table;
		}

		private LuaTable CreateStoreTable(LuaStore store)
		{
			var table = new LuaTable
			{
				["get"] = new LuaCallbackFunction((ctx, rawArgs) =>
				{
					var args = new LuaApiArgs(rawArgs, "store.get", "key");
					return [store.Get(args.Require<string>(0))];
				}),

				["get_or_add"] = new LuaCallbackFunction((ctx, rawArgs) =>
				{
					var args = new LuaApiArgs(rawArgs, "store.get_or_add", "key", "[default]");
					var key = args.Require<string>(0);
					LuaValue defaultValue = args.Has(1) ? args[1] : new LuaValue(new LuaTable());
					return [store.GetOrAdd(key, defaultValue, ctx.Warn)];
				}),

				["set"] = new LuaCallbackFunction((ctx, rawArgs) =>
				{
					var args = new LuaApiArgs(rawArgs, "store.set", "key", "value");
					store.Set(args.Require<string>(0), args[1], ctx.Warn);
					return [LuaValue.Nil];
				}),

				["remove"] = new LuaCallbackFunction((ctx, rawArgs) =>
				{
					var args = new LuaApiArgs(rawArgs, "store.remove", "key");
					return [LuaValue.FromBoolean(store.Remove(args.Require<string>(0), ctx.Warn))];
				}),

				["save"] = new LuaCallbackFunction((ctx, rawArgs) =>
				{
					store.Save(ctx.Warn);
					return [LuaValue.Nil];
				}),

				["contains"] = new LuaCallbackFunction((ctx, rawArgs) =>
				{
					var args = new LuaApiArgs(rawArgs, "store.contains", "key");
					return [LuaValue.FromBoolean(store.Contains(args.Require<string>(0)))];
				}),

				["move"] = new LuaCallbackFunction((ctx, rawArgs) =>
				{
					var args = new LuaApiArgs(rawArgs, "store.move", "old", "new");
					return [LuaValue.FromBoolean(store.Move(args.Require<string>(0), args.Require<string>(1), ctx.Warn))];
				}),

				["copy"] = new LuaCallbackFunction((ctx, rawArgs) =>
				{
					var args = new LuaApiArgs(rawArgs, "store.copy", "source", "destination");
					return [LuaValue.FromBoolean(store.Copy(args.Require<string>(0), args.Require<string>(1), ctx.Warn))];
				}),

				["keys"] = new LuaCallbackFunction((ctx, rawArgs) =>
				{
					var args = new LuaApiArgs(rawArgs, "store.keys", "[prefix]");
					var prefix = args.Optional(0, string.Empty);
					return [store.Keys(prefix)];
				}),

				["size"] = new LuaCallbackFunction((ctx, args) => [new LuaValue(store.Size())]),

				["clear"] = new LuaCallbackFunction((ctx, rawArgs) =>
				{
					store.Clear(ctx.Warn);
					return [LuaValue.Nil];
				}),

				["reload"] = new LuaCallbackFunction((ctx, rawArgs) =>
				{
					store.Reload();
					return [LuaValue.Nil];
				}),

				["import"] = new LuaCallbackFunction((ctx, rawArgs) =>
				{
					var args = new LuaApiArgs(rawArgs, "store.import", "path");
					var path = ResolveDataPath(args);
					try
					{
						return [LuaValue.True, new LuaValue(store.Import(path, ctx.Warn))];
					}
					catch (Exception exception) when (exception is System.Text.Json.JsonException or FormatException)
					{
						throw args.Error($"'{path}' is not a valid store file: {exception.Message}");
					}
				}),

				["export"] = new LuaCallbackFunction((ctx, rawArgs) =>
				{
					var args = new LuaApiArgs(rawArgs, "store.export", "path");
					var path = ResolveDataPath(args);
					return [LuaValue.True, new LuaValue(store.Export(path, ctx.Warn))];
				}),

				["path"] = store.FilePath is null ? LuaValue.Nil : new LuaValue(store.FilePath),
			};

			return table;
		}

		private string ResolveDataPath(LuaApiArgs args)
		{
			var path = args.Require<string>(0);
			if (path.Length == 0)
				throw args.Error("the path must not be empty.");

			var fullPath = workingDirectory.GetFullPath(path);
			if (Directory.Exists(fullPath))
				throw args.Error($"'{path}' is a directory, not a file.");

			return fullPath;
		}

		private static string EncodeStoreName(string function, string name)
		{
			if (string.IsNullOrEmpty(name))
				throw new LuaRuntimeException($"{function}: the store name must not be empty.");

			if (name is "." or "..")
				throw new LuaRuntimeException($"{function}: '{name}' is not a valid store name.");

			var encoded = new StringBuilder(name.Length);

			foreach (var b in Encoding.UTF8.GetBytes(name))
			{
				var c = (char)b;
				if (b < 0x80 && (char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
					encoded.Append(c);
				else
					encoded.Append('%').Append(b.ToString("X2"));
			}

			if (encoded.Length <= 120)
				return encoded.ToString();

			var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..8];
			return $"{encoded.ToString(0, 100)}~{hash}";
		}
	}
}
