using System.Collections.Concurrent;
using AsyncLua;
using AsyncLua.Values;
using Serilog;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// One namespace of the Lua state: the empty table scripts see, the values it serves, the children it owns, and
	/// who put each value there.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The face table carries nothing but its metatable at rest, which is what makes <c>__newindex</c> fire on every
	/// assignment. Values live in <see cref="Store"/> and child namespaces in <see cref="Children"/> - two separate
	/// axes, so a namespace name can never be confused with a published value. Every entry on either axis has an
	/// owner in <see cref="Owners"/>: <see cref="PlatformOwner"/> for what the runtime or a native API part put
	/// there, or the key of the script that published it.
	/// </para>
	/// <para>
	/// The one exception is a global a loader binds for the duration of a single run (<c>_NS</c>, <c>params</c>,
	/// <c>previous</c>): it sits in the face until the loader removes it. Anything else the face still holds after a
	/// load is that load's raw write and is adopted into the store.
	/// </para>
	/// </remarks>
	public sealed class LuaNamespace
	{
		/// <summary>
		/// The owner key of a value the platform itself put in the namespace, such as a child namespace or a default
		/// library member.
		/// </summary>
		public const string PlatformOwner = "%platform";

		private static readonly LuaValue GlobalKey = new(LuaVariables.GlobalTable);
		private static readonly LuaValue RawSetKey = new("rawset");
		private static readonly LuaValue RawGetKey = new("rawget");
		private static readonly LuaValue PairsKey = new("pairs");
		private static readonly LuaValue NextKey = new("next");

		private readonly Lock _gate = new();

		/// <summary>
		/// The state the namespace was constructed in: the baseline every reset restores.
		/// </summary>
		private readonly LuaTable _originalStore;

		private readonly HashSet<string> _originalNamespaces = new(StringComparer.Ordinal);
		private readonly ConcurrentDictionary<string, LuaNamespace> _children = new(StringComparer.Ordinal);
		private readonly ConcurrentDictionary<LuaValue, string> _owners = [];
		private readonly List<Manual> _manuals = [];

		/// <summary>
		/// The index of face table to namespace, held by the root only.
		/// </summary>
		private readonly ConcurrentDictionary<LuaTable, LuaNamespace>? _byTable;

		/// <summary>
		/// Whether this node is a tree root. Kept apart from <see cref="Parent"/> because a detached child has no parent
		/// either, and must not start behaving like a root.
		/// </summary>
		private readonly bool _isRoot;

		private volatile LuaLoadScope? _activeLoad;
		private Action<LuaNamespace, LuaValue, LuaValue, string?>? _valueRead;

		/// <summary>
		/// Gets the last segment of the path, or an empty string for the root.
		/// </summary>
		public string PathPart { get; }

		/// <summary>
		/// Gets the full dotted path, or an empty string for the root.
		/// </summary>
		public string Path { get; }

		/// <summary>
		/// Gets the name to show in a message or a log line, which spells the global table as <c>_G</c>.
		/// </summary>
		public string DisplayName => Path.Length == 0 ? LuaVariables.GlobalTable : Path;

		/// <summary>
		/// Gets the table the scripts see. It carries the metatable and no values of its own.
		/// </summary>
		public LuaTable Table { get; }

		/// <summary>
		/// Gets the table the values actually live in.
		/// </summary>
		public LuaTable Store { get; }

		/// <summary>
		/// Gets the namespace this one hangs off, or <see langword="null"/> for the root and for a detached node.
		/// </summary>
		public LuaNamespace? Parent { get; private set; }

		/// <summary>
		/// Gets the root of the tree this namespace belongs to.
		/// </summary>
		public LuaNamespace Root => Parent is null ? this : Parent.Root;

		/// <summary>
		/// Gets the child namespaces by their last path segment.
		/// </summary>
		public IReadOnlyDictionary<string, LuaNamespace> Children => _children;

		/// <summary>
		/// Gets the owner of every published value and child name, keyed by the key it is reachable as.
		/// </summary>
		public IReadOnlyDictionary<LuaValue, string> Owners => _owners;

		/// <summary>
		/// Gets the manuals of the scripts that currently publish into this namespace, in load order.
		/// </summary>
		public IReadOnlyList<Manual> Manuals
		{
			get
			{
				lock (_gate)
					return [.. _manuals];
			}
		}

		/// <summary>
		/// Gets a value indicating whether the namespace holds nothing: no value, no child and no manual.
		/// </summary>
		public bool IsEmpty
		{
			get
			{
				if (!_owners.IsEmpty || !_children.IsEmpty)
					return false;
				lock (_gate)
					return _manuals.Count == 0;
			}
		}

		/// <summary>
		/// Gets the load currently running against this tree, or <see langword="null"/> at rest.
		/// </summary>
		public LuaLoadScope? ActiveLoad => Root._activeLoad;

		/// <summary>
		/// Gets or sets the hook every read of a published value or a child table passes through while a load is
		/// running, so the runtime can report an undeclared dependency.
		/// </summary>
		public Action<LuaNamespace, LuaValue, LuaValue, string?>? ValueRead
		{
			get => Root._valueRead;
			set => Root._valueRead = value;
		}

		/// <summary>
		/// The manuals of one publishing script.
		/// </summary>
		public readonly record struct Manual(string Owner, string Text);

		/// <summary>
		/// Creates the root namespace around the state's global table, sealing everything the default libraries left
		/// in it.
		/// </summary>
		public LuaNamespace(LuaTable table) : this(table, string.Empty, null)
		{
		}

		private LuaNamespace(LuaTable table, string pathPart, LuaNamespace? parent)
		{
			ArgumentNullException.ThrowIfNull(table);

			Table = table;
			Parent = parent;
			PathPart = pathPart;
			Path = parent is null ? string.Empty : parent.Path.Length == 0 ? pathPart : parent.Path + "." + pathPart;
			_isRoot = parent is null;
			_byTable = _isRoot ? new(ReferenceEqualityComparer.Instance) : null;

			// The snapshot is taken before the face is emptied: what the table already held is the construction state,
			// and it is what a reset restores.
			_originalStore = table.DeepClone();
			table.Clear();

			// A table-valued string key is a namespace, not a value: it moves to the child axis, so the store keeps
			// only data. `_G` is the exception - the root publishes its own face, a clone of the old table would stay
			// raw and bypass the seal.
			var childTables = new List<(string Name, LuaTable Table)>();
			foreach (var entry in _originalStore.Entries)
			{
				if (entry.Key.Type != LuaType.String)
					continue;

				var key = entry.Key.AsStringUnsafe();
				if (parent is null && string.Equals(key, LuaVariables.GlobalTable, StringComparison.Ordinal))
				{
					_originalStore.Remove(entry.Key);
					continue;
				}

				if (entry.Value.Type != LuaType.Table)
					continue;

				var subTable = entry.Value.AsTableUnsafe();
				_originalStore.Remove(entry.Key);
				childTables.Add((key, subTable));
			}

			foreach (var entry in _originalStore.Entries)
				_owners[entry.Key] = PlatformOwner;

			Store = _originalStore.DeepClone();

			foreach (var (name, subTable) in childTables)
			{
				_originalNamespaces.Add(name);
				_children[name] = new LuaNamespace(subTable, name, this);
			}

			if (parent is null)
				InstallPrelude();

			InstallMetatable();
			Register();
		}

		/// <summary>
		/// Creates a detached copy of this tree, to be used as the globals of one isolated run.
		/// </summary>
		/// <remarks>
		/// The structure is copied (a new face and a new store per node) and the values are shared; every node builds
		/// its own metatable, so a write inside the copy can neither reach nor unseal the live tree.
		/// </remarks>
		public LuaNamespace Clone()
		{
			if (!_isRoot)
				throw new InvalidOperationException("Only the root namespace can be cloned.");

			return new LuaNamespace(this, null);
		}

		private LuaNamespace(LuaNamespace source, LuaNamespace? parent)
		{
			Table = new LuaTable();
			Parent = parent;
			PathPart = source.PathPart;
			Path = source.Path;
			_isRoot = parent is null;
			_byTable = _isRoot ? new(ReferenceEqualityComparer.Instance) : null;

			Store = new LuaTable();
			_originalStore = new LuaTable();

			foreach (var entry in source.Store.Entries)
			{
				// The prelude is bound to the node that publishes it, so a copy installs its own.
				if (parent is null && IsPreludeKey(entry.Key))
					continue;

				Store.Set(entry.Key, entry.Value);
				_originalStore.Set(entry.Key, entry.Value);
			}

			foreach (var (key, owner) in source._owners)
			{
				if (parent is null && IsPreludeKey(key))
					continue;
				_owners[key] = owner;
			}

			lock (source._gate)
				_manuals.AddRange(source._manuals);

			foreach (var name in source._originalNamespaces)
				_originalNamespaces.Add(name);

			foreach (var child in source._children.Values)
				_children[child.PathPart] = new LuaNamespace(child, this);

			if (parent is null)
				InstallPrelude();

			InstallMetatable();
			Register();
		}

		/// <summary>
		/// Reads a value the way Lua sees the namespace: a child namespace first, then a published value.
		/// </summary>
		public LuaValue Read(LuaValue key)
		{
			if (key.Type == LuaType.String && _children.TryGetValue(key.AsStringUnsafe(), out var child))
				return child.Table;

			return Store.Get(key);
		}

		/// <summary>
		/// Writes a value under the seal: a running load may only add new keys to its own namespace, a runtime write
		/// may add a new key anywhere but never replace a published one.
		/// </summary>
		/// <param name="key">The key to write.</param>
		/// <param name="value">The value to write, or <see cref="LuaNil.Instance"/> to withdraw the key.</param>
		/// <param name="writerKey">The script whose body made the write, or <see langword="null"/> outside a script.</param>
		public LuaValue Assign(LuaValue key, LuaValue value, string? writerKey)
		{
			if (Root._activeLoad is { } scope && writerKey is not null &&
				string.Equals(writerKey, scope.OwnerKey, StringComparison.Ordinal))
				return AssignDuringLoad(key, value, scope);

			return AssignAtRuntime(key, value);
		}

		private LuaValue AssignDuringLoad(LuaValue key, LuaValue value, LuaLoadScope scope)
		{
			// The load is the only time a script may publish, and only into the namespace it declared: a write that
			// leaks into a neighbour is the case the seal exists for.
			if (!ReferenceEquals(scope.Target, this))
				throw new LuaRuntimeException(
					$"script '{scope.OwnerKey}' may only write into its own namespace '{scope.Target.DisplayName}', not '{DisplayName}'");

			var keyText = KeyText(key);

			lock (_gate)
			{
				if (_owners.TryGetValue(key, out var owner) && !string.Equals(owner, scope.OwnerKey, StringComparison.Ordinal))
					throw new LuaRuntimeException(
						$"'{DisplayName}.{keyText}' is already published by '{owner}' and cannot be replaced");

				if (value.Type == LuaType.Nil)
				{
					Store.Remove(key);
					_owners.TryRemove(key, out _);
					scope.Written.Remove(keyText);
					return value;
				}

				// Rewriting its own key several times during one load is allowed: the last value wins.
				Store.Set(key, value);
				_owners[key] = scope.OwnerKey;
				scope.Written.Add(keyText);
				return value;
			}
		}

		private LuaValue AssignAtRuntime(LuaValue key, LuaValue value)
		{
			lock (_gate)
			{
				if (_owners.TryGetValue(key, out var owner))
					throw new LuaRuntimeException(
						$"'{DisplayName}.{KeyText(key)}' is already published by '{owner}' and cannot be replaced");

				// A runtime write is not sealed: the key it created stays replaceable.
				if (value.Type == LuaType.Nil)
					Store.Remove(key);
				else
					Store.Set(key, value);

				return value;
			}
		}

		/// <summary>
		/// Stores a value under an explicit owner, bypassing the seal for the platform's own bookkeeping.
		/// </summary>
		public void Publish(string key, LuaValue value, string owner) => Publish(new LuaValue(key), value, owner);

		/// <summary>
		/// Stores a value under an explicit owner, bypassing the seal for the platform's own bookkeeping.
		/// </summary>
		public void Publish(LuaValue key, LuaValue value, string owner)
		{
			lock (_gate)
			{
				Store.Set(key, value);
				_owners[key] = owner;
			}
		}

		/// <summary>
		/// Removes one published value, whoever owns it, for the platform's own bookkeeping.
		/// </summary>
		public void Withdraw(LuaValue key)
		{
			lock (_gate)
			{
				Store.Remove(key);
				_owners.TryRemove(key, out _);
			}
		}

		/// <summary>
		/// Attaches a manual to this namespace on behalf of the owner that publishes it.
		/// </summary>
		public void AddManual(string owner, string? text)
		{
			if (string.IsNullOrEmpty(text))
				return;

			lock (_gate)
				_manuals.Add(new Manual(owner, text));
		}

		/// <summary>
		/// Forgets every value the specified owner published here and in every descendant, and reports the full paths
		/// that went away.
		/// </summary>
		public List<string> Revoke(string owner)
		{
			var removed = new List<string>();
			foreach (var child in _children.Values)
				removed.AddRange(child.Revoke(owner));

			lock (_gate)
			{
				foreach (var (key, keyOwner) in _owners)
				{
					if (!string.Equals(keyOwner, owner, StringComparison.Ordinal))
						continue;

					Store.Remove(key);
					_owners.TryRemove(key, out _);
					removed.Add(KeyPath(key));
				}

				_manuals.RemoveAll(manual => string.Equals(manual.Owner, owner, StringComparison.Ordinal));
			}

			return removed;
		}

		/// <summary>
		/// Drops the child namespaces that hold nothing, deepest first, and reports the paths that went away.
		/// </summary>
		/// <remarks>
		/// A namespace the tree was constructed with is never dropped: it is part of the world a cold start builds,
		/// and a reset has to find it in place.
		/// </remarks>
		public List<string> Prune()
		{
			var pruned = new List<string>();
			foreach (var child in _children.Values)
			{
				pruned.AddRange(child.Prune());

				if (!child.IsEmpty || _originalNamespaces.Contains(child.PathPart))
					continue;
				if (!_children.TryRemove(child.PathPart, out var removed))
					continue;

				lock (_gate)
					_owners.TryRemove(new LuaValue(child.PathPart), out _);
				removed.Detach();
				pruned.Add(removed.DisplayName);
			}

			return pruned;
		}

		/// <summary>
		/// Returns the tree to the state it was constructed in: the baseline values, the original children, and no
		/// manual.
		/// </summary>
		public void ResetToDefaults()
		{
			lock (_gate)
			{
				Store.Clear();
				_owners.Clear();
				_manuals.Clear();

				foreach (var entry in _originalStore.Entries)
				{
					Store.Set(entry.Key, entry.Value);
					_owners[entry.Key] = PlatformOwner;
				}
			}

			foreach (var name in _originalNamespaces)
			{
				// The child name is a protected key of this namespace even though the table lives on the other axis.
				_owners[new LuaValue(name)] = PlatformOwner;

				if (_children.TryGetValue(name, out var child))
					child.ResetToDefaults();
			}

			foreach (var name in _children.Keys)
				if (!_originalNamespaces.Contains(name) && _children.TryRemove(name, out var removed))
					removed.Detach();

			if (_isRoot)
				InstallPrelude();
		}

		/// <summary>
		/// Moves whatever a load left in the face table into the store, sealing it to the loader.
		/// </summary>
		/// <remarks>
		/// Native API parts write with the raw table API, and a script can reach the same place through a table
		/// function or a namespace table it holds. At rest the face is empty, so every entry found there after a load
		/// is a raw write of that load - no before/after snapshot is needed.
		/// </remarks>
		public List<string> AdoptRawWrites(string owner)
		{
			var adopted = new List<string>();
			foreach (var entry in Table.Entries)
			{
				Table.Remove(entry.Key);

				// A raw write under a child's name would otherwise steal the protection that name carries.
				if (entry.Key.Type == LuaType.String && _children.ContainsKey(entry.Key.AsStringUnsafe()))
				{
					Log.Warning("Lua namespace '{Namespace}': raw write to '{Key}' ignored, the name is a child namespace",
						DisplayName, entry.Key.AsStringUnsafe());
					continue;
				}

				Publish(entry.Key, entry.Value, owner);
				adopted.Add(KeyText(entry.Key));
			}

			return adopted;
		}

		/// <summary>
		/// Resolves a dotted path to the namespace it names, or <see langword="null"/> when a segment is missing.
		/// </summary>
		public LuaNamespace? TryResolve(string path)
		{
			var node = this;
			foreach (var part in path.Split('.'))
			{
				if (!node._children.TryGetValue(part, out var child))
					return null;
				node = child;
			}

			return node;
		}

		/// <summary>
		/// Resolves a dotted path to the namespace it names, creating every missing segment.
		/// </summary>
		/// <remarks>
		/// A created child displaces a value published under the same name - logging it when that value had an owner -
		/// because a namespace beats a value in either load order and the store must not keep a key the child
		/// shadows. The namespace is recorded as touched by the load that resolved it, so the raw writes that name
		/// reaches afterwards are adopted too.
		/// </remarks>
		public LuaNamespace Resolve(string? path)
		{
			if (string.IsNullOrEmpty(path))
				return Root;

			var node = Root;
			foreach (var part in path.Split('.'))
				node = node.GetOrCreateChild(part);

			if (Root._activeLoad is { } scope)
				scope.Touched.Add(node);

			return node;
		}

		/// <summary>
		/// Gets the namespace a table belongs to, or <see langword="null"/> when the table is ordinary data.
		/// </summary>
		public LuaNamespace? FindByTable(LuaTable table) =>
			Root._byTable is { } index ? index.GetValueOrDefault(table) : null;

		/// <summary>
		/// Walks this namespace and every namespace below it, depth first.
		/// </summary>
		public IEnumerable<LuaNamespace> Enumerate()
		{
			yield return this;

			foreach (var child in _children.Values)
				foreach (var descendant in child.Enumerate())
					yield return descendant;
		}

		/// <summary>
		/// Marks a script load as running, so the guard attributes its writes to that script.
		/// </summary>
		internal void BeginLoad(LuaLoadScope scope) => Root._activeLoad = scope;

		/// <summary>
		/// Ends the running load.
		/// </summary>
		internal void EndLoad() => Root._activeLoad = null;

		/// <summary>
		/// Renders a Lua key as the name a namespace uses for it in a message or a log line.
		/// </summary>
		public static string KeyText(LuaValue key) => key.Type == LuaType.String ? key.AsStringUnsafe() : key.ToString();

		private string KeyPath(LuaValue key) => Path.Length == 0 ? KeyText(key) : Path + "." + KeyText(key);

		private static bool IsPreludeKey(LuaValue key) =>
			key == GlobalKey || key == RawSetKey || key == RawGetKey || key == PairsKey;

		/// <summary>
		/// Cuts the link to the parent once the tree no longer holds the node.
		/// </summary>
		/// <remarks>
		/// A Lua value can keep pointing at the face table of a node the tree dropped, and through the parent link that
		/// node would keep the whole tree alive. The node is orphaned at that moment, so the link goes with it.
		/// </remarks>
		private void Detach() => Parent = null;

		private LuaNamespace GetOrCreateChild(string part)
		{
			if (_children.TryGetValue(part, out var existing))
				return existing;

			lock (_gate)
			{
				if (_children.TryGetValue(part, out existing))
					return existing;

				var key = new LuaValue(part);
				if (_owners.TryRemove(key, out var displaced))
					Log.Warning("Lua namespace '{Child}' displaced the value '{Parent}.{Key}' published by '{Owner}'",
						Path.Length == 0 ? part : Path + "." + part, DisplayName, part, displaced);

				Store.Remove(key);
				_owners[key] = PlatformOwner;

				var child = new LuaNamespace(new LuaTable(), part, this);
				_children[part] = child;
				return child;
			}
		}

		private void Register()
		{
			if (Root._byTable is { } index)
				index[Table] = this;
		}

		/// <summary>
		/// Publishes the values the root itself provides: its own face, the two raw accessors that respect the seal, and
		/// a <c>pairs</c> that does not need the raw global table.
		/// </summary>
		/// <remarks>
		/// The built-in <c>pairs</c> looks <c>next</c> up through the raw global table, which the seal keeps empty, so it
		/// hands the loop <c>nil</c>; the override takes <c>next</c> from the store and otherwise follows the same rules.
		/// </remarks>
		private void InstallPrelude()
		{
			Publish(GlobalKey, Table, PlatformOwner);
			Publish(RawSetKey, new LuaCallbackFunction((ctx, args) => RawSet(ctx, args)), PlatformOwner);
			Publish(RawGetKey, new LuaCallbackFunction((ctx, args) => RawGet(args)), PlatformOwner);
			var nextValue = Store.Get(NextKey);
			if (nextValue.Type == LuaType.Function)
			{
				var next = nextValue.AsFunctionUnsafe();
				Publish(PairsKey, new LuaCallbackFunction((ctx, args) => PairsGlobal(ctx, args, next)), PlatformOwner);
			}
		}

		private void InstallMetatable()
		{
			var metatable = new LuaTable();
			metatable.Set(LuaMetatableEvent.Name,
				new LuaValue(Path.Length == 0 ? "namespace _G" : $"namespace {Path}"));
			metatable.Set(LuaMetatableEvent.MetaTable, new LuaValue("locked"));
			metatable.Set(LuaMetatableEvent.Index, new LuaCallbackFunction((ctx, args) => Index(ctx, args)));
			metatable.Set(LuaMetatableEvent.NewIndex, new LuaCallbackFunction((ctx, args) => NewIndex(ctx, args)));
			metatable.Set(LuaMetatableEvent.Pairs, new LuaCallbackFunction((ctx, args) => MergedPairs()));
			metatable.Set(LuaMetatableEvent.Len,
				new LuaCallbackFunction((ctx, args) => [new LuaValue(Store.Count + _children.Count)]));
			Table.Metatable = metatable;
		}

		private LuaValue[] Index(LuaCallingContext ctx, LuaValue[] args)
		{
			var key = args.Length > 1 ? args[1] : LuaValue.Nil;
			var value = Read(key);

			// Only a load can have an undeclared dependency, so the hook is not even asked outside one.
			if (value.Type != LuaType.Nil && Root._activeLoad is not null)
				Root._valueRead?.Invoke(this, key, value, (ctx.Ambient as LuaAmbientContext)?.ScriptKey);

			return [value];
		}

		private LuaValue[] NewIndex(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 3)
				throw new LuaRuntimeException($"namespace '{DisplayName}': an assignment needs a key and a value");

			Assign(args[1], args[2], (ctx.Ambient as LuaAmbientContext)?.ScriptKey);
			return [LuaValue.Nil];
		}

		/// <summary>
		/// Builds the iterator the namespace's <c>__pairs</c> hands out: a snapshot of the store entries followed by the
		/// child names and their tables.
		/// </summary>
		/// <remarks>
		/// A merged view cannot be handed to <c>next</c>, which walks one table, so the pairs are captured at the call
		/// and the returned closure advances through them; a write during the loop cannot tear the iteration.
		/// </remarks>
		private LuaValue[] MergedPairs()
		{
			var entries = new List<KeyValuePair<LuaValue, LuaValue>>(Store.Count + _children.Count);
			entries.AddRange(Store.Entries);
			foreach (var (name, child) in _children)
				entries.Add(new(new LuaValue(name), child.Table));

			var index = 0;
			var iterator = new LuaCallbackFunction((ctx, args) =>
			{
				if (index >= entries.Count)
					return [LuaValue.Nil];

				var entry = entries[index++];
				return [entry.Key, entry.Value];
			});

			return [iterator, Table, LuaValue.Nil];
		}

		/// <summary>
		/// The <c>pairs</c> the scripts see: the library's rules, except that the iterator is the stored <c>next</c>
		/// instead of one looked up in the emptied global table.
		/// </summary>
		private static LuaValue[] PairsGlobal(LuaCallingContext ctx, LuaValue[] args, LuaFunction next)
		{
			if (args.Length == 0)
				return [LuaValue.Nil];

			var target = args[0];
			var metatable = target.Type is LuaType.Table or LuaType.Function or LuaType.UserData or LuaType.Thread
				? target.AsObjectUnsafe().Metatable
				: null;

			if (metatable?.Get(LuaMetatableEvent.Pairs) is { } handlerValue && handlerValue.Type == LuaType.Function)
				return handlerValue.AsFunctionUnsafe().Invoke(ctx, [target]);

			var typeMetatable = ctx.State.TypeMetatables[(int)target.Type];
			if (metatable is null && typeMetatable is not null &&
				typeMetatable.Get(LuaMetatableEvent.Pairs) is { } typeValue && typeValue.Type == LuaType.Function)
				return typeValue.AsFunctionUnsafe().Invoke(ctx, [target]);

			if (target.Type != LuaType.Table)
				return [LuaValue.Nil];

			return [next, target.AsTableUnsafe(), LuaValue.Nil];
		}

		/// <summary>
		/// The <c>rawset</c> the scripts see: on a namespace it writes through the seal, on ordinary data it stays raw.
		/// </summary>
		private LuaValue[] RawSet(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 3)
				throw new LuaRuntimeException("rawset(table, key, value): 3 arguments expected.");
			if (args[0].Type != LuaType.Table)
				throw new LuaRuntimeException("rawset(table, key, value): argument 1 must be a table.");

			var table = args[0].AsTableUnsafe();

			if (Root.FindByTable(table) is { } ns)
				ns.Assign(args[1], args[2], (ctx.Ambient as LuaAmbientContext)?.ScriptKey);
			else
				table.Set(args[1], args[2]);

			return [table];
		}

		/// <summary>
		/// The <c>rawget</c> the scripts see: on a namespace it reads what Lua would read, on ordinary data it stays raw.
		/// </summary>
		private LuaValue[] RawGet(LuaValue[] args)
		{
			if (args.Length < 2)
				throw new LuaRuntimeException("rawget(table, key): 2 arguments expected.");
			if (args[0].Type != LuaType.Table)
				throw new LuaRuntimeException("rawget(table, key): argument 1 must be a table.");

			var table = args[0].AsTableUnsafe();

			var value = Root.FindByTable(table) is { } ns ? ns.Read(args[1]) : table.Get(args[1]);
			return [value];
		}
	}
}
