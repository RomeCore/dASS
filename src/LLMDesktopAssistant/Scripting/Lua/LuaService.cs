using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.StructuredValues.Converters;
using Serilog;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The Lua runtime of one chat: the state itself, the namespaces it serves, and the seal that protects them.
	/// </summary>
	/// <remarks>
	/// Which scripts are loaded, in what order, and what has to be reloaded when an addon changes belongs to
	/// <see cref="Scripts"/>. This class knows only how to run a body, how a namespace answers a read or a write, and
	/// how to rebuild the runtime from its snapshot.
	/// </remarks>
	[ChatService]
	public class LuaService : Disposable
	{
		private readonly LuaState _lua;
		private readonly IServiceProvider _services;

		private readonly LuaTable _globalTableSnapshot;
		private readonly Dictionary<LuaType, LuaTable> _typeMetatablesSnapshot;
		private readonly HashSet<string> _reportedForeignReads = new(StringComparer.Ordinal);

		private readonly Dictionary<string, LuaNamespace> _namespaceRegistry = new(StringComparer.Ordinal);
		private readonly Dictionary<LuaTable, LuaNamespace> _namespaceByTable = new(ReferenceEqualityComparer.Instance);

		private LuaNamespace _globalNamespace = null!;

		/// <summary>
		/// Gets the script tree of this chat: the load plan, what is applied, and the passes that keep it in sync.
		/// </summary>
		public LuaScriptTree Scripts { get; }

		/// <summary>
		/// Gets the namespaces currently registered, with the global table reported as <see langword="null"/>.
		/// </summary>
		public IReadOnlyList<string?> Namespaces
		{
			get
			{
				var names = _namespaceRegistry.Values
					.Where(ns => ns.Name.Length > 0)
					.Select(ns => ns.Name)
					.OrderBy(name => name, StringComparer.Ordinal)
					.ToList<string?>();

				names.Insert(0, null);
				return names;
			}
		}

		/// <summary>
		/// Gets the script whose body is running, or <see langword="null"/> outside a load.
		/// </summary>
		internal LuaLoadScope? LoadScope { get; set; }

		/// <summary>
		/// Gets the registered namespaces, in no particular order.
		/// </summary>
		internal IReadOnlyCollection<LuaNamespace> NamespaceRegistry => _namespaceRegistry.Values;

		public LuaService(IAddonSetCollector<LuaScriptInfo> scriptSetCollector, IServiceProvider services)
		{
			_services = services;

			_lua = new LuaState();
			_lua.LoadDefaultLibraries();
			_lua.AmbientContext = new LuaAmbientContext
			{
				Lua = this,
				Services = services
			};

			_globalTableSnapshot = _lua.Globals.DeepClone();
			_typeMetatablesSnapshot = _lua.TypeMetatables.ToDictionary();

			_globalNamespace = CreateGlobalNamespace();

			Scripts = new LuaScriptTree(scriptSetCollector, this);
		}

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
				Scripts.Dispose();
		}

		/// <summary>
		/// Gets the namespace with the specified dotted name, or <see langword="null"/> when it does not exist.
		/// </summary>
		/// <param name="namespaceName">The dotted namespace name, an empty string or <c>_G</c> for the global table.</param>
		public LuaNamespace? TryGetNamespace(string namespaceName)
		{
			if (namespaceName is "" or LuaVariables.GlobalTable)
				return _globalNamespace;

			return _namespaceRegistry.GetValueOrDefault(namespaceName);
		}

		/// <summary>
		/// Gets the namespace a table belongs to, or <see langword="null"/> when the table is ordinary data.
		/// </summary>
		public LuaNamespace? GetNamespaceByTable(LuaTable table) => _namespaceByTable.GetValueOrDefault(table);

		/// <summary>
		/// Resolves a namespace and hands out its table, for a native API part that publishes sub-namespaces of its own.
		/// </summary>
		public LuaTable ResolveNamespaceTable(string namespaceName) => ResolveNamespace(namespaceName).Table;

		/// <summary>
		/// Attaches manuals to a namespace on behalf of a native API part that owns it.
		/// </summary>
		public void AddNamespaceManual(LuaNamespace ns, string owner, string? manuals)
		{
			if (!string.IsNullOrEmpty(manuals))
				ns.Manuals.Add(new LuaNamespace.Manual(owner, manuals));
		}

		/// <summary>
		/// Writes into a namespace, applying the seal a script load applies: a published value cannot be replaced,
		/// a new one can.
		/// </summary>
		public LuaValue SetNamespaceValue(LuaNamespace ns, LuaValue key, LuaValue value, string? writerKey = null)
		{
			var keyText = LuaNamespace.KeyText(key);

			// The load scope only applies to the chunk that is loading. A writer that names itself (the `__newindex`
			// callback) must match it; a writer that cannot (the replaced `rawset`) is taken as the loading chunk.
			if (LoadScope is { } scope &&
				(writerKey is null || string.Equals(writerKey, scope.OwnerKey, StringComparison.Ordinal)))
			{
				if (!ReferenceEquals(scope.Target, ns))
					throw new LuaRuntimeException(
						$"script '{scope.OwnerKey}' may only write into its own namespace '{scope.Target.DisplayName}', not '{ns.DisplayName}'");

				if (ns.Owners.TryGetValue(keyText, out var currentOwner) &&
					!string.Equals(currentOwner, scope.OwnerKey, StringComparison.Ordinal))
					throw new LuaRuntimeException(
						$"'{ns.DisplayName}.{keyText}' is already published by '{currentOwner}' and cannot be replaced");

				if (value.Type == LuaType.Nil)
				{
					ns.Store.Set(key, LuaNil.Instance);
					ns.Owners.Remove(keyText);
					scope.Written.Remove(keyText);
					return value;
				}

				ns.Store.Set(key, value);
				ns.Owners[keyText] = scope.OwnerKey;
				scope.Written.Add(keyText);
				return value;
			}

			if (ns.Owners.ContainsKey(keyText))
				throw new LuaRuntimeException(
					$"'{ns.DisplayName}.{keyText}' is already published by '{ns.Owners[keyText]}' and cannot be replaced");

			ns.Store.Set(key, value);
			return value;
		}

		/// <summary>
		/// Resolves a dotted namespace name to its namespace, creating the table and the intermediate namespaces.
		/// </summary>
		internal LuaNamespace ResolveNamespace(string? namespaceName)
		{
			var name = namespaceName ?? string.Empty;
			if (name.Length == 0)
				return _globalNamespace;
			if (_namespaceRegistry.TryGetValue(name, out var existing))
				return existing;

			var dot = name.LastIndexOf('.');
			var parent = dot > 0 ? ResolveNamespace(name[..dot]) : _globalNamespace;
			var part = dot > 0 ? name[(dot + 1)..] : name;

			var ns = new LuaNamespace(name, new LuaTable(), parent);
			InstallMetatable(ns);
			_namespaceRegistry[name] = ns;
			_namespaceByTable[ns.Table] = ns;
			Log.Debug("Lua namespace '{Namespace}' created", name);

			// A child namespace table is published by the platform, so no script can displace it.
			parent.Children[part] = ns;
			parent.Publish(part, ns.Table, LuaNamespace.PlatformOwner);

			// Whatever the running load writes into this namespace has to be adopted once it finishes.
			if (LoadScope is { } scope)
				scope.Touched.TryAdd(ns, ns.SnapshotKeys());

			return ns;
		}

		/// <summary>
		/// Drops every value the specified owner published, everywhere, and prunes the namespaces that became empty.
		/// </summary>
		internal void RevokeEverywhere(string owner)
		{
			foreach (var ns in _namespaceRegistry.Values)
				ns.Revoke(owner);

			PruneNamespaces();
		}

		/// <summary>
		/// Drops the namespaces that lost their last value, child and manual, deepest first.
		/// </summary>
		internal void PruneNamespaces()
		{
			var orphans = _namespaceRegistry.Values
				.Where(ns => ns.Parent is not null && ns.Store.Count == 0 && ns.Children.Count == 0 && ns.Manuals.Count == 0)
				.OrderByDescending(ns => ns.Name.Length)
				.ToList();

			foreach (var ns in orphans)
			{
				if (ns.Parent is not { } parent)
					continue;

				_namespaceRegistry.Remove(ns.Name);
				_namespaceByTable.Remove(ns.Table);
				parent.Children.Remove(PartName(ns.Name));
				parent.Withdraw(PartName(ns.Name));
				Log.Debug("Lua namespace '{Namespace}' pruned", ns.Name);
			}
		}

		/// <summary>
		/// Rebuilds the runtime from the snapshot taken before any script loaded: the globals, the type metatables and
		/// the namespace registry.
		/// </summary>
		internal void ResetEnvironment()
		{
			_lua.Globals.Clear();
			foreach (var kvp in _globalTableSnapshot.Entries)
				_lua.Globals.Set(kvp.Key, kvp.Value);
			_lua.Globals.Set(LuaVariables.GlobalTable, _lua.Globals);

			_lua.TypeMetatables.Clear();
			foreach (var kvp in _typeMetatablesSnapshot)
				_lua.TypeMetatables[kvp.Key] = kvp.Value.DeepClone();

			_namespaceRegistry.Clear();
			_namespaceByTable.Clear();
			_reportedForeignReads.Clear();
			LoadScope = null;
			_globalNamespace = CreateGlobalNamespace();
		}

		/// <summary>
		/// Reports the reads the load held back, now that the body is finished and a precise value read has had its
		/// chance to be reported first.
		/// </summary>
		internal void FlushNamespaceReads(LuaLoadScope scope)
		{
			foreach (var (keyPath, owners) in scope.NamespaceReads)
				if (!owners.Any(scope.ReportedOwners.Contains))
					Report(keyPath, string.Join(", ", owners), scope);
		}

		private static string PartName(string namespaceName)
		{
			var dot = namespaceName.LastIndexOf('.');
			return dot < 0 ? namespaceName : namespaceName[(dot + 1)..];
		}

		private LuaNamespace CreateGlobalNamespace()
		{
			var ns = new LuaNamespace(string.Empty, _lua.Globals, parent: null);
			InstallMetatable(ns);
			_namespaceRegistry[string.Empty] = ns;
			_namespaceByTable[_lua.Globals] = ns;
			_lua.Globals.Set(LuaVariables.GlobalTable, _lua.Globals);

			// The seal's own raw access belongs to the runtime, not to a toggleable API part: a user may switch the
			// dofile helpers off, but not the guard that keeps `rawset` inside the namespace rules.
			_lua.Globals.Set("rawset", new LuaCallbackFunction((ctx, args) => RawSet(args)));
			_lua.Globals.Set("rawget", new LuaCallbackFunction((ctx, args) => RawGet(args)));
			return ns;
		}

		private void InstallMetatable(LuaNamespace ns)
		{
			var metatable = new LuaTable();
			metatable.Set(LuaMetatableEvent.Name, new LuaString(ns.Name.Length == 0 ? "namespace _G" : $"namespace {ns.Name}"));
			metatable.Set(LuaMetatableEvent.MetaTable, new LuaString("locked"));
			metatable.Set(LuaMetatableEvent.Index, new LuaCallbackFunction((ctx, args) => Index(ctx, ns, args)));
			metatable.Set(LuaMetatableEvent.NewIndex, new LuaCallbackFunction((ctx, args) => NewIndex(ctx, ns, args)));
			metatable.Set(LuaMetatableEvent.Pairs, new LuaCallbackFunction((ctx, args) => Pairs(ns)));
			metatable.Set(LuaMetatableEvent.Len, new LuaCallbackFunction((ctx, args) => new LuaTuple(new LuaNumber(ns.Store.Count))));
			ns.Table.Metatable = metatable;
		}

		private LuaTuple Index(LuaCallingContext ctx, LuaNamespace ns, LuaValue[] args)
		{
			var key = args.Length > 1 ? args[1] : LuaNil.Instance;
			var value = ns.Store.Get(key);

			if (value.Type != LuaType.Nil && LoadScope is { } scope)
				ReportForeignRead(ctx, ns, key, value, scope);

			return new LuaTuple(value);
		}

		/// <summary>
		/// Reports a value the loading script read from another script without declaring the dependency.
		/// </summary>
		/// <remarks>
		/// A platform value - a child namespace table, a native API function - is always available and is not a
		/// dependency. Reading the table of a namespace that has file-script contributors does count: taking the table
		/// and calling into it later is exactly the stale-reference case the warning exists for.
		/// </remarks>
		private void ReportForeignRead(LuaCallingContext ctx, LuaNamespace ns, LuaValue key, LuaValue value, LuaLoadScope scope)
		{
			// Only the loading script's own chunk can have an undeclared dependency: a read made by a callback that
			// another script registered belongs to that script and carries its context, and a read from an
			// unattributed context (a tool, `lua-execute`) is not a load at all.
			if (!string.Equals((ctx.Ambient as LuaAmbientContext)?.ScriptKey, scope.OwnerKey, StringComparison.Ordinal))
				return;

			var keyText = LuaNamespace.KeyText(key);

			if (ns.Owners.TryGetValue(keyText, out var owner) && IsFileScriptOwner(owner))
			{
				if (string.Equals(owner, scope.OwnerKey, StringComparison.Ordinal) ||
					IsCovered(scope.Dependencies, owner, ns.Name))
					return;

				// A value read is the precise signal, so it is reported now and suppresses the coarser
				// "read the namespace table" line for the same owner once the load finishes.
				scope.ReportedOwners.Add(owner);
				Report($"{ns.DisplayName}.{keyText}", owner, scope);
				return;
			}

			if (value is not LuaTable table || !_namespaceByTable.TryGetValue(table, out var child))
				return;

			var contributors = child.Owners.Values
				.Where(IsFileScriptOwner)
				.Where(contributor => !string.Equals(contributor, scope.OwnerKey, StringComparison.Ordinal))
				.Distinct()
				.ToList();

			if (contributors.Count == 0 || IsCovered(scope.Dependencies, null, child.Name))
				return;
			if (contributors.Any(contributor => IsCovered(scope.Dependencies, contributor, null)))
				return;

			// Deferred: if the same load goes on to read a value from one of these owners, that precise line is
			// enough and this one would only repeat the dependency in coarser words.
			scope.NamespaceReads.Add((child.Name, contributors));
		}

		private void Report(string keyPath, string owner, LuaLoadScope scope)
		{
			// Reported once per script and key, not once per read: a body reads the same value many times.
			if (_reportedForeignReads.Add($"{scope.OwnerKey}|{keyPath}"))
				Log.Warning("Lua script '{Script}' reads '{KeyPath}' published by '{Owner}' without declaring the dependency",
					scope.OwnerKey, keyPath, owner);
		}

		/// <summary>
		/// Determines whether a value was published by a file script rather than by the platform or a native API part.
		/// </summary>
		private static bool IsFileScriptOwner(string owner) =>
			!owner.StartsWith("%native", StringComparison.Ordinal) &&
			!string.Equals(owner, LuaNamespace.PlatformOwner, StringComparison.Ordinal);

		/// <summary>
		/// Determines whether the declared dependencies already cover the owner of a value or the namespace it lives in.
		/// </summary>
		private static bool IsCovered(IReadOnlyList<string> dependencies, string? ownerKey, string? namespaceName)
		{
			foreach (var dependency in dependencies)
			{
				if (ownerKey is not null && string.Equals(dependency, ownerKey, StringComparison.OrdinalIgnoreCase))
					return true;

				if (namespaceName is not null && dependency.StartsWith("ns$", StringComparison.Ordinal) &&
					string.Equals(dependency[3..], namespaceName, StringComparison.Ordinal))
					return true;
			}

			return false;
		}

		private LuaTuple NewIndex(LuaCallingContext ctx, LuaNamespace ns, LuaValue[] args)
		{
			if (args.Length < 3)
				throw new LuaRuntimeException($"namespace '{ns.DisplayName}': an assignment needs a key and a value");

			// A write made by another script's callback is a runtime write, not a write of the loading script.
			SetNamespaceValue(ns, args[1], args[2], (ctx.Ambient as LuaAmbientContext)?.ScriptKey);
			return new LuaTuple(LuaNil.Instance);
		}

		private LuaTuple Pairs(LuaNamespace ns)
		{
			// Handing back the store itself keeps `pairs` an ordinary raw iteration over the real values.
			var next = _lua.Globals.Get("next");
			return new LuaTuple(next, ns.Store, LuaNil.Instance);
		}

		/// <summary>
		/// The <c>rawset</c> the scripts see: on a namespace it follows the seal, on ordinary data it stays raw.
		/// </summary>
		/// <remarks>
		/// The library version walks past every metatable, which is exactly the hole the seal would have.
		/// </remarks>
		private LuaTuple RawSet(LuaValue[] args)
		{
			if (args.Length < 3)
				throw new LuaRuntimeException("rawset(table, key, value): 3 arguments expected.");
			if (args[0] is not LuaTable table)
				throw new LuaRuntimeException("rawset(table, key, value): argument 1 must be a table.");

			if (GetNamespaceByTable(table) is { } ns)
				SetNamespaceValue(ns, args[1], args[2]);
			else
				table.Set(args[1], args[2]);

			return new LuaTuple(table);
		}

		/// <summary>
		/// The <c>rawget</c> the scripts see: on a namespace it reads the store, on ordinary data it stays raw.
		/// </summary>
		private LuaTuple RawGet(LuaValue[] args)
		{
			if (args.Length < 2)
				throw new LuaRuntimeException("rawget(table, key): 2 arguments expected.");
			if (args[0] is not LuaTable table)
				throw new LuaRuntimeException("rawget(table, key): argument 1 must be a table.");

			var value = GetNamespaceByTable(table) is { } ns ? ns.Store.Get(args[1]) : table.Get(args[1]);
			return new LuaTuple(value);
		}

		/// <summary>
		/// Marks the call as belonging to the loading script, so a namespace read or write can be attributed to the
		/// chunk that made it instead of to whoever happens to be loading.
		/// </summary>
		private void ApplyLoadAmbient(LuaCallingContext ctx)
		{
			if (LoadScope is not { } scope)
				return;

			ctx.Ambient = new LuaAmbientContext
			{
				Lua = this,
				Services = _services,
				ScriptKey = scope.OwnerKey
			};
		}

		/// <summary>
		/// Gets the current Lua runtime state.
		/// </summary>
		public LuaState GetState() => _lua;

		/// <summary>
		/// Creates a snapshot of the current Lua runtime.
		/// </summary>
		/// <returns>A new Lua runtime with a copy of the current global table.</returns>
		public LuaState CreateSnapshotRuntime()
		{
			return _lua.CreateSnapshot();
		}

		/// <summary>
		/// Executes the provided Lua code.
		/// </summary>
		/// <param name="lua">The Lua code to execute.</param>
		/// <param name="modifyGlobals">Action used to modify cloned _G table. If not null, the globals will be cloned and passed to this action, then passed to Lua.</param>
		/// <returns>The result of the Lua execution.</returns>
		public LuaTuple Execute(string lua, Action<LuaTable>? modifyGlobals = null,
			CancellationToken cancellationToken = default)
		{
			var globals = _lua.Globals;
			if (modifyGlobals != null)
			{
				globals = globals.ShallowClone();
				modifyGlobals(globals);
				globals.Set(LuaVariables.GlobalTable, globals);
			}
			return _lua.Execute(lua, editContext: ctx =>
			{
				ApplyLoadAmbient(ctx);
				ctx.Globals = globals;
			}, cancellationToken: cancellationToken);
		}

		/// <summary>
		/// Executes the provided Lua code and captures any output generated by print statements.
		/// </summary>
		/// <param name="lua">The Lua code to execute.</param>
		/// <param name="printOutput">The list to capture output into.</param>
		/// <param name="modifyGlobals">Action used to modify cloned _G table. If not null, the globals will be cloned and passed to this action, then passed to Lua.</param>
		/// <returns>The result of the Lua execution.</returns>
		public LuaTuple Execute(string lua, Action<string> printOutput, Action<LuaTable>? modifyGlobals = null,
			CancellationToken cancellationToken = default)
		{
			var globals = _lua.Globals;
			if (modifyGlobals != null)
			{
				globals = globals.ShallowClone();
				modifyGlobals(globals);
				globals.Set(LuaVariables.GlobalTable, globals);
			}
			return _lua.Execute(lua, editContext: ctx =>
			{
				ApplyLoadAmbient(ctx);
				ctx.Globals = globals;
				ctx.Print = printOutput;
			}, cancellationToken: cancellationToken);
		}

		/// <summary>
		/// Executes the provided Lua code.
		/// </summary>
		/// <param name="lua">The Lua code to execute.</param>
		/// <param name="modifyGlobals">Action used to modify cloned _G table. If not null, the globals will be cloned and passed to this action, then passed to Lua.</param>
		/// <returns>The result of the Lua execution.</returns>
		public Task<LuaTuple> ExecuteAsync(string lua, Action<LuaTable>? modifyGlobals = null,
			CancellationToken cancellationToken = default)
		{
			var globals = _lua.Globals;
			if (modifyGlobals != null)
			{
				globals = globals.ShallowClone();
				modifyGlobals(globals);
				globals.Set(LuaVariables.GlobalTable, globals);
			}
			return _lua.ExecuteAsync(lua, editContext: ctx =>
			{
				ApplyLoadAmbient(ctx);
				ctx.Globals = globals;
			}, cancellationToken: cancellationToken);
		}

		/// <summary>
		/// Executes the provided Lua code and captures any output generated by print statements.
		/// </summary>
		/// <param name="lua">The Lua code to execute.</param>
		/// <param name="printOutput">The list to capture output into.</param>
		/// <param name="modifyGlobals">Action used to modify cloned _G table. If not null, the globals will be cloned and passed to this action, then passed to Lua.</param>
		/// <returns>The result of the Lua execution.</returns>
		public Task<LuaTuple> ExecuteAsync(string lua, Action<string> printOutput, Action<LuaTable>? modifyGlobals = null,
			CancellationToken cancellationToken = default)
		{
			var globals = _lua.Globals;
			if (modifyGlobals != null)
			{
				globals = globals.ShallowClone();
				modifyGlobals(globals);
				globals.Set(LuaVariables.GlobalTable, globals);
			}
			return _lua.ExecuteAsync(lua, editContext: ctx =>
			{
				ApplyLoadAmbient(ctx);
				ctx.Globals = globals;
				ctx.Print = printOutput;
			}, cancellationToken: cancellationToken);
		}
	}
}
