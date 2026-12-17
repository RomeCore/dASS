using System.Text;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	[LuaApi(chatScoped: true)]
	public class LuaApiManuals : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "manuals";

		/// <inheritdoc/>
		public override string Description => "Discovery helpers that list the available Lua API namespaces and print the manuals of any namespace.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.manuals");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.manuals.description");

		/// <inheritdoc/>
		public override string? Namespace => null;

		/// <inheritdoc/>
		public override string? Manuals => """
			--- namespaces([mode]) - global function

			Gets the value containing the available Lua API namespaces.

			Parameters:
			  - mode: string - the return mode (optional):
			    - "string" (default) - returns a string containing the available
			      namespaces, separated by newlines (e.g. "dass\ndass.tool").
			    - "table" - returns a table containing the available namespaces
			      (e.g. { "dass", "dass.tool" }).

			Returns: string or table, depending on the mode parameter.

			--- manuals(namespace) - global function

			Gets the documentation (manuals) for a given Lua API namespace.
			Use this to explore what functions and features are available.

			Parameters:
			  - namespace (one or more): string or table - dot-separated namespace path,
			    e.g. dass, dass.tool, dass.chat, fs, time
			    strings are supported too - "dass", "dass.hook", "random", "web"

			Returns: string - the manuals text for the requested namespace(s).

			Returns an error if the namespace does not exist
			or has no manuals registered.

			Examples:
			  print(namespaces())
			  local namespaces = namespaces("table")
			  print(manuals(dass))
			  print(manuals(dass.tool, dass.tool.result, fs, time))
			""";

		private readonly IServiceProvider _services;

		public LuaApiManuals(IServiceProvider services)
		{
			_services = services;
		}

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			globals["namespaces"] = new LuaCallbackFunction(Namespaces);
			globals["manuals"] = new LuaCallbackFunction(PrintManuals);
			return null;
		}

		private LuaValue[] Namespaces(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "namespaces", "[mode]");
			bool isTable = args.Optional<string>(0) == "table";

			var lua = _services.GetRequiredService<LuaService>();

			if (isTable)
			{
				var result = new LuaTable();
				foreach (var ns in lua.Namespaces)
					result.Append(ns ?? LuaVariables.GlobalTable);
				return [result];
			}
			else
			{
				var result = new StringBuilder();
				foreach (var ns in lua.Namespaces)
					result.AppendLine(ns ?? LuaVariables.GlobalTable);
				return [new LuaValue(result.ToString())];
			}
		}

		private LuaValue[] PrintManuals(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "manuals", "namespace");
			var lua = _services.GetRequiredService<LuaService>();
			var result = new StringBuilder();

			for (int i = 0; i < args.Count; i++)
			{
				var nsArg = args[i];
				LuaNamespace? ns;

				if (nsArg.Type == LuaType.String)
					ns = lua.TryGetNamespace(nsArg.AsStringUnsafe());
				else if (nsArg.Type == LuaType.Table)
					ns = ResolveTable(lua, nsArg.AsTableUnsafe());
				else
					return [new LuaValue($"Error: invalid namespace argument at index {i + 1}.")];

				if (ns is null)
					return [new LuaValue($"Error: namespace '{nsArg}' not found.")];

				var nsPath = ns.DisplayName;

				if (ns.Manuals.Count == 0)
				{
					result.AppendLine($"No manuals found for namespace '{nsPath}'.");
				}
				else
				{
					result.AppendLine($"--- Manuals for namespace '{nsPath}' ---");
					result.AppendLine();

					foreach (var manual in ns.Manuals)
						result.AppendLine(manual.Text.TrimEnd()).AppendLine();
				}
			}

			return [new LuaValue(result.ToString().TrimEnd())];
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
