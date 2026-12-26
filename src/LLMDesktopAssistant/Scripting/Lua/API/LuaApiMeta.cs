using System.Text;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	[LuaApi(chatScoped: true)]
	public class LuaApiMeta : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "meta";

		/// <inheritdoc/>
		public override bool IsFixed => true;

		/// <inheritdoc/>
		public override string Description => "Discovery helpers that list the available Lua API namespaces and their owners, check whether a script or API is loaded, and read the manuals of any script or API.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.meta");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.meta.description");

		/// <inheritdoc/>
		public override string? Namespace => null;

		/// <inheritdoc/>
		public override string? Manuals => """
			--- namespaces([mode]) -> table|string

			Gets the available Lua API namespaces.

			Parameters:
			  - mode: string - the return mode (optional):
			    - "table" (default) - returns a table containing the available
			      namespaces (e.g. { "_G", "dass", "dass.tool" }).
			    - "string" - returns a string containing the available namespaces,
			      one per line (e.g. "_G\ndass\ndass.tool").

			Returns: table or string, depending on the mode parameter.

			--- owners(namespace) -> table or nil

			Lists the names of the scripts and APIs that publish into a namespace.
			Every listed name can be passed to manuals() to read its documentation.

			Parameters:
			  - namespace: string or table - dot-separated namespace path
			    (e.g. "dass.tool", "fs") or the namespace table itself
			    (e.g. dass.tool, fs). "" and _G name the global namespace.

			Returns: table or nil - an array of script/API names,
			e.g. { "dass-agent", "dass-agent-task" } for "dass.agent".
			Nil if the namespace does not exist.

			--- manuals(owner) -> string or nil

			Gets the documentation (manuals) of one script or API by its name.
			Use this to explore what functions and features are available.

			Parameters:
			  - owner: string - the name of a script or API, as listed by
			    owners(namespace) or by the "addon-*" tools for a Lua script
			    addon (e.g. "dass-tool", "fs", "gitlib").

			Returns: string or nil - the manuals text of that script or API.
			Nil if the owner does not exist or has no manuals registered.

			--- print_namespace_manuals(namespaces...) -> string

			Gets the documentation (manuals) of every script and API published
			in the given namespace(s). A shortcut for owners(namespace) followed
			by manuals(owner) when only the namespace is known.

			Parameters:
			  - namespaces (one or more): string or table - dot-separated namespace
			    path, e.g. "dass", "dass.tool", "dass.chat", "fs", "time", or the
			    namespace table itself (e.g. dass.tool, fs, time).

			Returns: string - the manuals text for the requested namespace(s).

			--- is_available(owner) -> bool

			Checks whether the Lua script or API with the given name is loaded
			in this chat's Lua state.

			Parameters:
			  - owner: string - the name of a script or API, the same name
			    manuals() takes.

			Returns: boolean - true when the script or API is loaded.

			Examples:
			  local ns = namespaces()                      -- table of namespace paths
			  print(namespaces("string"))                  -- one path per line
			  local ow = owners("dass.agent")              -- { "dass-agent", "dass-agent-task" }
			  print(table.concat(ow, "\n"))                -- one per line
			  print(manuals("dass-tool"))                  -- manuals of one script/API
			  print(print_namespace_manuals(fs, time))     -- manuals of whole namespaces
			  print(is_available("gitlib"))
			""";

		private readonly IServiceProvider _services;

		public LuaApiMeta(IServiceProvider services)
		{
			_services = services;
		}

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			globals["namespaces"] = new LuaCallbackFunction(Namespaces);
			globals["owners"] = new LuaCallbackFunction(Owners);
			globals["manuals"] = new LuaCallbackFunction(OwnerManuals);
			globals["print_namespace_manuals"] = new LuaCallbackFunction(PrintNamespaceManuals);
			globals["is_available"] = new LuaCallbackFunction(IsAvailable);
			return null;
		}

		private LuaValue[] Namespaces(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "namespaces", "[mode]");
			var mode = args.Optional<string>(0) ?? "table";
			if (mode is not ("table" or "string"))
				throw args.Error($"argument 1 (mode) must be \"table\" or \"string\", got \"{mode}\".");

			var lua = _services.GetRequiredService<LuaService>();
			var namespaces = lua.Namespaces;

			if (mode == "table")
			{
				var result = new LuaTable();
				foreach (var ns in namespaces)
					result.Append(ns ?? LuaVariables.GlobalTable);
				return [result];
			}

			var text = new StringBuilder();
			foreach (var ns in namespaces)
				text.AppendLine(ns ?? LuaVariables.GlobalTable);
			return [new LuaValue(text.ToString())];
		}

		private LuaValue[] Owners(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "owners", "namespace");
			var lua = _services.GetRequiredService<LuaService>();

			if (ResolveArgument(args, lua, 0) is not { } ns)
				return [new LuaValue($"Error: namespace '{args[0]}' not found.")];

			var result = new LuaTable();
			foreach (var owner in CollectOwners(ns))
				result.Append(owner);

			return [result];
		}

		private LuaValue[] OwnerManuals(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "manuals", "owner");
			if (args.Count > 1)
				throw args.Error("only one owner name is expected.");

			var owner = args.Require<string>(0);
			var lua = _services.GetRequiredService<LuaService>();

			var text = new StringBuilder();
			var isKnown = lua.Scripts.Statuses.ContainsKey(owner);

			foreach (var ns in lua.EnumerateNamespaces())
			{
				isKnown |= ns.Owners.Values.Contains(owner, StringComparer.Ordinal);

				foreach (var manual in ns.Manuals)
				{
					if (!string.Equals(manual.Owner, owner, StringComparison.Ordinal))
						continue;

					isKnown = true;
					AppendManual(text, manual);
				}
			}

			if (text.Length == 0)
			{
				return [new LuaValue(isKnown
					? $"No manuals found for '{owner}'."
					: $"Error: '{owner}' is not a known script or API.")];
			}

			return [new LuaValue(text.ToString().TrimEnd())];
		}

		private LuaValue[] PrintNamespaceManuals(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "print_namespace_manuals", "namespace");
			if (args.Count == 0)
				throw args.Error("at least one namespace argument is expected.");

			var lua = _services.GetRequiredService<LuaService>();
			var text = new StringBuilder();

			for (var index = 0; index < args.Count; index++)
			{
				if (ResolveArgument(args, lua, index) is not { } ns)
					return [new LuaValue($"Error: namespace '{args[index]}' not found.")];

				if (ns.Manuals.Count == 0)
				{
					text.AppendLine($"No manuals found for namespace '{ns.DisplayName}'.");
					continue;
				}

				text.AppendLine($"--- Manuals for namespace '{ns.DisplayName}' ---");

				foreach (var manual in ns.Manuals)
					AppendManual(text, manual);
			}

			return [new LuaValue(text.ToString().TrimEnd())];
		}

		private LuaValue[] IsAvailable(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "is_available", "owner");
			var owner = args.Require<string>(0);
			var lua = _services.GetRequiredService<LuaService>();

			var loaded = lua.Scripts.Statuses.TryGetValue(owner, out var status) &&
				status.State == LuaScriptLoadState.Loaded;

			return [LuaValue.FromBoolean(loaded)];
		}

		/// <summary>
		/// Resolves one namespace argument: a dotted path string or the namespace table itself.
		/// </summary>
		private static LuaNamespace? ResolveArgument(LuaApiArgs args, LuaService lua, int index)
		{
			var value = args[index];

			if (value.Type == LuaType.String)
				return lua.TryGetNamespace(value.AsStringUnsafe());

			if (value.Type == LuaType.Table)
				return ResolveTable(lua, value.AsTableUnsafe());

			throw args.Error($"argument {index + 1} (namespace) must be a namespace path string or a namespace table, got {value.TypeName}.");
		}

		/// <summary>
		/// Lists the owners that hold a value or a manual in the namespace, without the platform's own entries and
		/// ordered so repeated calls agree.
		/// </summary>
		private static List<string> CollectOwners(LuaNamespace ns)
		{
			var owners = new HashSet<string>(StringComparer.Ordinal);

			foreach (var owner in ns.Owners.Values)
				if (!string.Equals(owner, LuaNamespace.PlatformOwner, StringComparison.Ordinal))
					owners.Add(owner);

			foreach (var manual in ns.Manuals)
				if (!string.Equals(manual.Owner, LuaNamespace.PlatformOwner, StringComparison.Ordinal))
					owners.Add(manual.Owner);

			return [.. owners.OrderBy(owner => owner, StringComparer.Ordinal)];
		}

		/// <summary>
		/// Appends one manual's text, separated from the previous one by a blank line.
		/// </summary>
		private static void AppendManual(StringBuilder text, LuaNamespace.Manual manual)
		{
			if (text.Length > 0)
				text.AppendLine();

			text.AppendLine(manual.Text.TrimEnd());
		}

		/// <summary>
		/// Resolves a table argument to the namespace it stands for, including a table of the copy an isolated run works
		/// on, which the live index does not know.
		/// </summary>
		/// <remarks>
		/// A copy carries the same <c>__name</c> as its original, so the manuals of the live namespace of that name are
		/// the right answer. The fallback is read-only on purpose: it must never let a write reach the live tree through
		/// a table of a copy.
		/// </remarks>
		private static LuaNamespace? ResolveTable(LuaService lua, LuaTable table)
		{
			if (lua.GetNamespaceByTable(table) is { } live)
				return live;

			if (table.Metatable is not { } metatable)
				return null;

			var name = metatable.Get(LuaMetatableEvent.Name);
			if (name.Type != LuaType.String)
				return null;

			var nameText = name.AsStringUnsafe();
			var path = nameText.StartsWith("namespace ", StringComparison.Ordinal)
				? nameText["namespace ".Length..]
				: nameText;

			return lua.TryGetNamespace(path);
		}
	}
}
