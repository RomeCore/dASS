using AsyncLua;
using AsyncLua.Values;
using Serilog;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// Owns the Lua world of one chat: the state, the namespace tree that seals it, and the single way the world is
	/// rebuilt.
	/// </summary>
	/// <remarks>
	/// What runs and when is not its business - <see cref="LuaScriptTree"/> decides that. This class manages the
	/// environment only: the construction snapshot of the type metatables, the reset that returns the state to it,
	/// and the attribution of the reads a load makes into somebody else's namespace.
	/// </remarks>
	public sealed class LuaStateManager
	{
		private readonly Dictionary<LuaType, LuaTable> _typeMetatables;
		private readonly HashSet<string> _reportedForeignReads = new(StringComparer.Ordinal);

		/// <summary>
		/// Gets the Lua state of the chat.
		/// </summary>
		public LuaState State { get; }

		/// <summary>
		/// Gets the root namespace, which wraps the state's global table.
		/// </summary>
		public LuaNamespace Root { get; }

		/// <summary>
		/// Creates the state, loads the default libraries and seals everything they left in the global table.
		/// </summary>
		public LuaStateManager()
		{
			State = new LuaState();
			State.LoadDefaultLibraries();

			// The type metatables are not part of any namespace, so their construction state is kept here.
			_typeMetatables = new Dictionary<LuaType, LuaTable>();
			for (int i = 0; i < State.TypeMetatables.Length; i++)
				if (State.TypeMetatables[i] is { } metatable)
					_typeMetatables[(LuaType)i] = metatable.DeepClone();

			Root = new LuaNamespace(State.Globals);
			Root.ValueRead = ReportValueRead;
			LockTypeMetatables();
		}

		/// <summary>
		/// Creates a detached copy of the global namespace for one isolated execution.
		/// </summary>
		public LuaNamespace CloneGlobals() => Root.Clone();

		/// <summary>
		/// Returns the state to the snapshot taken when the manager was created: the namespace tree, the type
		/// metatables and the read-report bookkeeping.
		/// </summary>
		/// <remarks>
		/// This is the way back from a script that corrupted the state through a path the seal does not cover, so it
		/// stays an explicit recovery step. The global table keeps its identity - the state cannot be given another
		/// one - which is why the tree rewinds in place instead of being rebuilt.
		/// </remarks>
		public void ResetEnvironment()
		{
			Root.EndLoad();
			Root.ResetToDefaults();

			Array.Clear(State.TypeMetatables);
			foreach (var (type, metatable) in _typeMetatables)
				State.TypeMetatables[(int)type] = metatable.DeepClone();
			LockTypeMetatables();

			_reportedForeignReads.Clear();
		}

		/// <summary>
		/// Reports the namespace reads a load held back, now that the body is finished and a precise value read has had
		/// its chance to be reported first.
		/// </summary>
		public void FlushNamespaceReads(LuaLoadScope scope)
		{
			foreach (var (keyPath, owners) in scope.NamespaceReads)
				if (!owners.Any(scope.ReportedOwners.Contains))
					Report(keyPath, string.Join(", ", owners), scope);
		}

		/// <summary>
		/// Reports a value or a child table the loading script read without declaring its owner as a dependency.
		/// </summary>
		/// <remarks>
		/// A platform value - a child namespace table, a native API function - is always available and is not a
		/// dependency. Reading the table of a namespace that has file-script contributors does count: taking the table
		/// and calling into it later is exactly the stale-reference case the warning exists for.
		/// </remarks>
		private void ReportValueRead(LuaNamespace ns, LuaValue key, LuaValue value, string? ambientScriptKey)
		{
			if (Root.ActiveLoad is not { } scope)
				return;

			// Only the loading script's own chunk can have an undeclared dependency: a read made by a callback that
			// another script registered belongs to that script and carries its own context.
			if (!string.Equals(ambientScriptKey, scope.OwnerKey, StringComparison.Ordinal))
				return;

			// `_NS` is bound into the global table for the duration of the load; reading your own namespace table is
			// not a dependency on anybody else.
			if (value.Type == LuaType.Table && ReferenceEquals(value.AsTableUnsafe(), scope.Target.Table))
				return;

			if (ns.Owners.TryGetValue(key, out var owner) && IsFileScriptOwner(owner))
			{
				if (string.Equals(owner, scope.OwnerKey, StringComparison.Ordinal) ||
					IsCovered(scope.Dependencies, owner, ns.Path))
					return;

				// A value read is the precise signal, so it is reported now and suppresses the coarser
				// "read the namespace table" line for the same owner once the load finishes.
				scope.ReportedOwners.Add(owner);
				Report($"{ns.DisplayName}.{LuaNamespace.KeyText(key)}", owner, scope);
				return;
			}

			if (value.Type != LuaType.Table || Root.FindByTable(value.AsTableUnsafe()) is not { } child)
				return;

			var contributors = child.Owners.Values
				.Where(IsFileScriptOwner)
				.Where(contributor => !string.Equals(contributor, scope.OwnerKey, StringComparison.Ordinal))
				.Distinct()
				.ToList();

			if (contributors.Count == 0 || IsCovered(scope.Dependencies, null, child.Path))
				return;
			if (contributors.Any(contributor => IsCovered(scope.Dependencies, contributor, null)))
				return;

			// Deferred: if the same load goes on to read a value from one of these owners, that precise line is
			// enough and this one would only repeat the dependency in coarser words.
			scope.NamespaceReads.Add((child.Path, contributors));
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
		private static bool IsFileScriptOwner(string owner) => !owner.StartsWith('%');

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

		private void LockTypeMetatables()
		{
			// A type metatable is shared by every value of its type: whoever can reach it rewrites the behaviour of
			// the whole state at once, so it reports the lock instead of itself.
			foreach (var metatable in State.TypeMetatables)
				metatable?.Set(LuaMetatableEvent.MetaTable, new LuaValue("locked"));
		}
	}
}
