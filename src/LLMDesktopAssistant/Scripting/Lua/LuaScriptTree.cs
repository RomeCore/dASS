using System.Collections.Immutable;
using AsyncLua.Values;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.StructuredValues.Converters;
using Serilog;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// Owns the script tree of one chat: the load plan, what is currently applied to the Lua state, and the passes
	/// that keep the two in sync.
	/// </summary>
	/// <remarks>
	/// Collection changes are only triggers. A file reload arrives as a short burst of events (the old instance is
	/// dropped, the new one added), so the reconcile is debounced and always compares the applied state against the
	/// state the set ends up in. <see cref="LuaService"/> owns the runtime and knows nothing about scripts.
	/// </remarks>
	public sealed class LuaScriptTree : Disposable
	{
		private static readonly TimeSpan DebounceDelay = TimeSpan.FromMilliseconds(50);
		private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(500);

		private readonly LuaService _lua;
		private readonly IAddonSetCollector<LuaScriptInfo> _collector;
		private readonly Lock _lock = new();
		private readonly AddonSet<LuaScriptInfo> _scripts;
		private readonly Dictionary<string, AppliedScript> _applied = new(StringComparer.Ordinal);
		private readonly List<string> _appliedOrder = [];
		private readonly HashSet<string> _blocked = new(StringComparer.Ordinal);
		private readonly HashSet<string> _reportedCycles = new(StringComparer.Ordinal);
		private readonly Dictionary<string, LuaScriptLoadStatus> _failures = new(StringComparer.Ordinal);
		private readonly Timer _reconcileTimer;
		private bool _reconcilePending;

		// Replaced wholesale after every pass: a reader gets a consistent snapshot without taking the lock.
		private volatile IReadOnlyDictionary<string, LuaScriptLoadStatus> _statuses =
			ImmutableDictionary<string, LuaScriptLoadStatus>.Empty;

		internal LuaScriptTree(IAddonSetCollector<LuaScriptInfo> collector, LuaService lua)
		{
			_lua = lua;
			_collector = collector;
			_scripts = collector.GetAddonsForChat();
			_scripts.Addons.CollectionChanged += ScriptsCollectionChanged;
			_reconcileTimer = new Timer(_ => OnReconcileTimer(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

			RefreshAllScripts();
		}

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (!disposing)
				return;

			TeardownAll(isDisable: true);
			_scripts.Addons.CollectionChanged -= ScriptsCollectionChanged;
			_reconcileTimer.Dispose();
		}

		private void ScriptsCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
		{
			// The event is only a trigger: what actually changed is decided by the diff against the applied state, and
			// that diff also covers a reorder inside a cycle, where the order is the plan.
			RequestReconcile();
		}

		/// <summary>
		/// Gets the load status of every script of the effective set of this chat, keyed by script key.
		/// </summary>
		public IReadOnlyDictionary<string, LuaScriptLoadStatus> Statuses => _statuses;

		/// <summary>
		/// Gets the load status of one script, or an unknown status when no pass has looked at it yet.
		/// </summary>
		/// <param name="scriptKey">The key of the script.</param>
		/// <param name="isNative">Whether the script is a native API host; used only for the fallback status.</param>
		public LuaScriptLoadStatus GetStatus(string scriptKey, bool isNative = false) =>
			_statuses.TryGetValue(scriptKey, out var status) ? status : LuaScriptLoadStatus.Unknown(scriptKey, isNative);

		/// <summary>
		/// Raised after a pass published a new status map.
		/// </summary>
		/// <remarks>
		/// The handler runs on the thread of the pass while the tree still holds its lock: it receives an immutable
		/// snapshot and must not call back into the tree. UI listeners post the work to the dispatcher instead.
		/// </remarks>
		public event Action<IReadOnlyDictionary<string, LuaScriptLoadStatus>>? StatusesChanged;

		/// <summary>
		/// Drops the shared Lua state back to the snapshot taken before any script loaded and runs every script addon
		/// again, the native API addons included.
		/// </summary>
		/// <remarks>
		/// This is the way back from a script that corrupted the state through a path the seal does not cover, so it
		/// stays available as an explicit recovery step rather than as the reaction to every addon change. A refresh
		/// already in progress makes the call a no-op, since the running refresh is about to do exactly this.
		/// </remarks>
		public void RefreshAllScripts()
		{
			if (!_lock.TryEnter())
			{
				_reconcilePending = true;
				_reconcileTimer.Change(RetryDelay, Timeout.InfiniteTimeSpan);
				return;
			}

			try
			{
				Log.Information("Lua state reset: {Count} scripts in the effective set, applied={Applied}",
					_scripts.Count, _applied.Count);

				TeardownAll(isDisable: false);
				_blocked.Clear();
				_failures.Clear();
				_lua.ResetEnvironment();
				ReconcileOnce();
			}
			catch (Exception ex)
			{
				Log.Error(ex, "Failed to refresh scripts: {Error}", ex);
			}
			finally
			{
				_lock.Exit();
			}
		}

		/// <summary>
		/// Applies the pending changes now instead of waiting for the debounce.
		/// </summary>
		/// <remarks>
		/// Internal on purpose: the debounce is part of the contract for callers, and only a test needs the same pass at
		/// a deterministic point. <see cref="RefreshAllScripts"/> is the public way to force work.
		/// </remarks>
		internal void ReconcileNow()
		{
			_reconcilePending = true;
			if (!TryReconcile())
				_reconcileTimer.Change(RetryDelay, Timeout.InfiniteTimeSpan);
		}

		/// <summary>
		/// Marks the applied state as stale and schedules the reconcile after a short quiet period.
		/// </summary>
		/// <remarks>
		/// A single edit arrives as a short burst of collection changes: a file reload drops the old instance and adds
		/// the new one as two events, and a set rebuild patches every key. A reconcile in the middle of that burst sees
		/// a script that is about to come back as missing - and unloads it together with everything that depends on it.
		/// Waiting for the burst to end makes one pass against the final state.
		/// </remarks>
		private void RequestReconcile()
		{
			_reconcilePending = true;
			_reconcileTimer.Change(DebounceDelay, Timeout.InfiniteTimeSpan);
		}

		private void OnReconcileTimer()
		{
			if (!_reconcilePending || TryReconcile())
				return;

			// Another pass holds the lock: the request stays pending and is retried, never dropped.
			_reconcileTimer.Change(RetryDelay, Timeout.InfiniteTimeSpan);
		}

		/// <summary>
		/// Reconciles the applied scripts against the effective set, or leaves the request pending when another pass
		/// is already running, so the retry timer picks it up later.
		/// </summary>
		private bool TryReconcile()
		{
			if (!_reconcilePending)
				return true;
			if (!_lock.TryEnter())
			{
				Log.Debug("Lua reconcile deferred: another reconcile pass is running");
				return false;
			}

			try
			{
				while (_reconcilePending)
				{
					_reconcilePending = false;
					ReconcileOnce();
				}

				return true;
			}
			catch (Exception ex)
			{
				Log.Error(ex, "Failed to reconcile Lua scripts: {Error}", ex);
				return true;
			}
			finally
			{
				_lock.Exit();
			}
		}

		/// <summary>
		/// Diffs the applied scripts against the effective set and applies the difference: dependents are torn down
		/// first, then dependencies are loaded first.
		/// </summary>
		private void ReconcileOnce()
		{
			var desired = _scripts.ToDictionary(script => script.Key, StringComparer.Ordinal);
			var plan = LuaScriptLoadPlan.Build([.. desired.Values]);

			var changed = new List<string>();
			var removed = new List<string>();

			foreach (var (key, script) in desired)
			{
				if (!_applied.TryGetValue(key, out var applied))
				{
					changed.Add(key);
					Log.Debug("Lua script '{Script}' is new and will be loaded", key);
					continue;
				}

				var projection = BuildProjection(script);
				if (!applied.Projection.Equals(projection))
				{
					changed.Add(key);
					Log.Information("Lua script '{Script}' changed ({What}) and will be reloaded",
						key, DescribeDifference(applied.Projection, projection));
					continue;
				}

				// The Lua world is unchanged; only the addon instance behind it moved (a title or description edit).
				var previousPath = applied.Script.Path;
				applied.Script = script;

				if (!string.Equals(previousPath, script.Path, StringComparison.Ordinal))
					Log.Information("Lua script '{Script}' moved '{From}' -> '{To}', no reload",
						key, previousPath ?? "(none)", script.Path ?? "(none)");
			}

			foreach (var key in _applied.Keys)
				if (!desired.ContainsKey(key))
				{
					removed.Add(key);
					Log.Information("Lua script '{Script}' is gone and will be unloaded", key);
				}

			// `Order` is cosmetic everywhere except inside a cycle, where it is the only thing that decides who loads
			// first. A changed internal order therefore means the world a cold start would build differs from the one in
			// memory, so the whole component is reloaded in its new order.
			foreach (var cycle in plan.Cycles)
			{
				var appliedOrder = _appliedOrder.Where(cycle.Contains).ToList();
				if (appliedOrder.Count != cycle.Count || appliedOrder.SequenceEqual(cycle))
					continue;

				Log.Information("Lua cycle [{Cycle}] changed its internal order and will be reloaded",
					string.Join(", ", cycle));
				changed.AddRange(cycle.Where(key => !changed.Contains(key)));
			}

			ReportPlan(plan);

			if (changed.Count == 0 && removed.Count == 0)
			{
				Log.Debug("Lua reconcile: nothing changed");
				PublishStatuses(desired, plan);
				return;
			}

			// Optional dependencies count here too: an optional reader also captured what it read while loading.
			var affected = Close(changed.Concat(removed), plan.AffectedDependencies);
			affected.UnionWith(desired.Keys.Where(key => plan.Blocked.Contains(key) && _applied.ContainsKey(key)));

			Log.Debug("Lua reconcile: changed=[{Changed}], removed=[{Removed}], affected=[{Affected}]",
				string.Join(", ", changed), string.Join(", ", removed), string.Join(", ", affected));

			for (var index = _appliedOrder.Count - 1; index >= 0; index--)
			{
				var key = _appliedOrder[index];
				if (affected.Contains(key))
					Unload(key, willExist: desired.ContainsKey(key) && !plan.Blocked.Contains(key));
			}

			foreach (var key in plan.Order)
			{
				if (!affected.Contains(key) || plan.Blocked.Contains(key))
					continue;
				if (!desired.TryGetValue(key, out var script))
					continue;

				try
				{
					LoadScript(script);
				}
				catch (Exception ex)
				{
					// The script is not applied, so the only trace of the failure left for the card is this record.
					_failures[script.Key] = LuaScriptLoadStatus.Failed(script.Key, script.IsNative, ex,
						DateTimeOffset.Now);
					Log.Error(ex, "Failed to load script '{Script}': {Error}", script.Name, ex);
				}
			}

			PublishStatuses(desired, plan);
		}

		/// <summary>
		/// Removes one script from the Lua world: its handlers run first, then every value it published is withdrawn.
		/// </summary>
		/// <param name="key">The key of the script to remove.</param>
		/// <param name="willExist">
		/// Whether the plan expects the script to be back after this pass; its handler gets <c>false</c> when it is a
		/// before-update call and <c>true</c> when it is a before-disable one.
		/// </param>
		private void Unload(string key, bool willExist)
		{
			if (!_applied.Remove(key, out var applied))
				return;

			_appliedOrder.Remove(key);

			try
			{
				var handler = willExist ? applied.Cleanup?.BeforeUpdate : applied.Cleanup?.BeforeDisable;
				handler?.Invoke(!willExist);
			}
			catch (Exception ex)
			{
				Log.Error(ex, "Error during cleanup of script '{Script}': {Error}", key, ex);
			}

			var revoked = _lua.RevokeEverywhere(key);

			Log.Information("Lua script '{Script}' unloaded: disable={Disable}, handler={Handler}, revoked=[{Revoked}]",
				key, !willExist, DescribeRole(applied.Cleanup, willExist), string.Join(", ", revoked));
		}

		private void TeardownAll(bool isDisable)
		{
			for (var index = _appliedOrder.Count - 1; index >= 0; index--)
			{
				if (!_applied.TryGetValue(_appliedOrder[index], out var applied))
					continue;

				try
				{
					var handler = isDisable ? applied.Cleanup?.BeforeDisable : applied.Cleanup?.BeforeUpdate;
					handler?.Invoke(isDisable);
				}
				catch (Exception ex)
				{
					Log.Error(ex, "Error during script cleanup: {Error}", ex);
				}
			}

			_applied.Clear();
			_appliedOrder.Clear();
		}

		private void LoadScript(LuaScriptInfo script)
		{
			var globals = _lua.GetState().Globals;
			var target = _lua.ResolveNamespace(script.Namespace);
			var parameters = script.ResolveParams();

			// Optional dependencies count as declared too: the author named the relationship even though a missing
			// target must not block the load, so reading its namespace is not an undeclared dependency.
			IReadOnlyList<string> declared = [
				.. script.Dependencies.Select(dependency => dependency.DependencyName),
				.. script.OptionalDependencies.Select(dependency => dependency.DependencyName)];

			// The load is the script's only input surface: `params` exists while the body runs and never leaks
			// into the shared state or into the next script. The target is resolved before the load starts, so it has
			// to be recorded by hand; every other namespace the body resolves records itself.
			var scope = new LuaLoadScope(script.Key, target, new HashSet<string>(StringComparer.Ordinal),
				[target], declared);

			Log.Information("Lua script '{Script}' loading: namespace='{Namespace}', declared=[{Declared}]",
				script.Key, target.DisplayName, string.Join(", ", declared));

			LuaScriptCleanup? cleanup = null;
			_lua.BeginLoad(scope);
			try
			{
				if (parameters is not null)
					globals["params"] = parameters.ToLuaValue();

				try
				{
					cleanup = script.Loader(globals, target.Table, _lua);
				}
				finally
				{
					globals.Remove("params");
				}
			}
			catch
			{
				// A body that died half way must not leave its keys published: the script is not applied, so
				// nothing would ever revoke them. Adopt what it wrote, then revoke it as one unit.
				AdoptRawWrites(scope, script.Key);
				_lua.RevokeEverywhere(script.Key);
				throw;
			}
			finally
			{
				_lua.EndLoad();
			}

			_lua.FlushNamespaceReads(scope);

			// A load can reach other namespaces too (a native API part that publishes sub-namespaces), so every
			// namespace it touched gets the same treatment.
			AdoptRawWrites(scope, script.Key);

			target.AddManual(script.Key, script.Manuals);

			_applied[script.Key] = new AppliedScript(script, BuildProjection(script), cleanup);
			_appliedOrder.Remove(script.Key);
			_appliedOrder.Add(script.Key);
			_failures.Remove(script.Key);

			Log.Information("Lua script '{Script}' loaded: namespace='{Namespace}', values={Values}, cleanup={Cleanup}",
				script.Key, target.DisplayName, target.Owners.Count(pair => pair.Value == script.Key),
				DescribeCleanup(cleanup));
		}

		/// <summary>
		/// Moves the values a load left directly in a namespace table into its store, sealing them to the loader.
		/// </summary>
		/// <remarks>
		/// Native API parts write with the raw table API, and a script can reach the same place through table
		/// functions, so the face of every namespace the load resolved is drained when the body finishes.
		/// </remarks>
		private static void AdoptRawWrites(LuaLoadScope scope, string owner)
		{
			foreach (var ns in scope.Touched)
			{
				var adopted = ns.AdoptRawWrites(owner);
				if (adopted.Count > 0)
					Log.Debug("Lua script '{Script}' raw writes adopted into '{Namespace}': [{Keys}]",
						owner, ns.DisplayName, string.Join(", ", adopted));
			}
		}

		/// <summary>
		/// Expands a seed set with every script that transitively depends on one of its members.
		/// </summary>
		private static HashSet<string> Close(IEnumerable<string> seeds,
			IReadOnlyDictionary<string, IReadOnlyList<string>> dependencies)
		{
			var dependents = new Dictionary<string, List<string>>(StringComparer.Ordinal);
			foreach (var (key, deps) in dependencies)
				foreach (var dependency in deps)
				{
					if (!dependents.TryGetValue(dependency, out var list))
						dependents[dependency] = list = [];
					list.Add(key);
				}

			var result = new HashSet<string>(seeds, StringComparer.Ordinal);
			var queue = new Queue<string>(result);
			while (queue.TryDequeue(out var key))
			{
				if (!dependents.TryGetValue(key, out var list))
					continue;

				foreach (var dependent in list)
					if (result.Add(dependent))
						queue.Enqueue(dependent);
			}

			return result;
		}

		/// <summary>
		/// Reports the cycles and the blocked scripts once per distinct problem, so a reconcile loop does not flood
		/// the log with the same line.
		/// </summary>
		private void ReportPlan(LuaScriptLoadPlan plan)
		{
			Log.Debug("Lua load plan: order=[{Order}], blocked=[{Blocked}]",
				string.Join(", ", plan.Order), string.Join(", ", plan.Blocked));

			foreach (var cycle in plan.Cycles)
			{
				var signature = string.Join('|', cycle);
				if (_reportedCycles.Add(signature))
					Log.Warning("Cyclic Lua script dependency: {Cycle}. Loading them by Order, then name.",
						string.Join(", ", cycle));
			}

			_blocked.IntersectWith(plan.Blocked);
			foreach (var key in plan.Blocked)
				if (_blocked.Add(key) && plan.MissingDependencies.TryGetValue(key, out var dependency))
					Log.Error("Lua script '{Script}' is not loaded: dependency '{Dependency}' is not available",
						key, dependency.ToString());
		}

		/// <summary>
		/// Rebuilds the status of every script of the effective set after a pass and publishes it when it changed.
		/// </summary>
		private void PublishStatuses(IReadOnlyDictionary<string, LuaScriptInfo> desired, LuaScriptLoadPlan plan)
		{
			// Only a blocked script needs the available set, and reading it may re-read the addon sources.
			var available = plan.Blocked.Count > 0 ? _collector.GetAvailableAddons() : null;
			var statuses = new Dictionary<string, LuaScriptLoadStatus>(desired.Count, StringComparer.Ordinal);

			foreach (var (key, script) in desired)
			{
				if (plan.Blocked.Contains(key))
				{
					// A blocked script is never attempted, so an older failure would report the wrong reason.
					_failures.Remove(key);
					statuses[key] = BuildBlockedStatus(key, script, plan, available);
					continue;
				}

				if (_failures.TryGetValue(key, out var failure))
					statuses[key] = failure;
				else if (_applied.ContainsKey(key))
					statuses[key] = LuaScriptLoadStatus.Loaded(key, script.IsNative);
				else
					statuses[key] = LuaScriptLoadStatus.Unknown(key, script.IsNative);
			}

			foreach (var key in _failures.Keys.Where(key => !desired.ContainsKey(key)).ToList())
				_failures.Remove(key);

			if (IsSameMap(_statuses, statuses))
				return;

			_statuses = statuses;
			StatusesChanged?.Invoke(statuses);
		}

		/// <summary>
		/// Builds the status of a blocked script: the blocked scripts it hangs from and the entry that finally
		/// failed to resolve.
		/// </summary>
		private static LuaScriptLoadStatus BuildBlockedStatus(string key, LuaScriptInfo script,
			LuaScriptLoadPlan plan, AddonSet<LuaScriptInfo>? available)
		{
			var chain = new List<string>();
			var current = key;
			AddonDependency? entry = null;

			while (chain.Count < 16)
			{
				if (plan.DirectMissingDependencies.TryGetValue(current, out var direct))
				{
					entry = direct;
					break;
				}

				if (!plan.MissingDependencies.TryGetValue(current, out var culprit))
					break;

				chain.Add(culprit.DependencyName);
				current = culprit.DependencyName;
			}

			if (entry is null)
				return LuaScriptLoadStatus.Blocked(key, script.IsNative, string.Empty,
					LuaScriptBlockedReason.Missing, [.. chain]);

			var reason = available is null
				? LuaScriptBlockedReason.Missing
				: ResolveBlockedReason(entry.Value, available);

			return LuaScriptLoadStatus.Blocked(key, script.IsNative, entry.Value.ToString(), reason, [.. chain]);
		}

		/// <summary>
		/// Decides whether the unresolved entry names an addon that is missing, broken, switched off or of a
		/// version that does not satisfy the dependency.
		/// </summary>
		private static LuaScriptBlockedReason ResolveBlockedReason(AddonDependency entry, AddonSet<LuaScriptInfo> available)
		{
			const string namespacePrefix = "ns$";

			var name = entry.DependencyName;
			IEnumerable<LuaScriptInfo> candidates;
			if (name.StartsWith(namespacePrefix, StringComparison.Ordinal))
			{
				var ns = name[namespacePrefix.Length..];
				candidates = available.Where(script =>
					string.Equals(script.Namespace ?? string.Empty, ns, StringComparison.Ordinal));
			}
			else
			{
				candidates = available.Where(script =>
					string.Equals(script.Key, name, StringComparison.Ordinal)
					|| string.Equals(script.Name, name, StringComparison.OrdinalIgnoreCase)
					|| script.Aliases.Contains(name, StringComparer.OrdinalIgnoreCase));
			}

			var resolved = candidates.ToList();
			if (resolved.Count == 0)
				return LuaScriptBlockedReason.Missing;

			if (entry.VersionRestrictions is not null)
			{
				resolved = resolved.Where(script => LuaScriptLoadPlan.MatchesVersion(script, entry)).ToList();
				if (resolved.Count == 0)
					return LuaScriptBlockedReason.VersionMismatch;
			}

			// An addon present in the available set but never in the effective one is either broken or switched off;
			// the two need different fixes, so the status keeps them apart.
			return resolved.Any(script => !script.IsValid)
				? LuaScriptBlockedReason.Invalid
				: LuaScriptBlockedReason.Disabled;
		}

		/// <summary>
		/// Compares two published maps field by field: the status records hold lists, so record equality would
		/// report a change on every pass.
		/// </summary>
		private static bool IsSameMap(IReadOnlyDictionary<string, LuaScriptLoadStatus> current,
			IReadOnlyDictionary<string, LuaScriptLoadStatus> next)
		{
			if (current.Count != next.Count)
				return false;

			foreach (var (key, status) in next)
			{
				if (!current.TryGetValue(key, out var existing) || !IsSameStatus(existing, status))
					return false;
			}

			return true;
		}

		private static bool IsSameStatus(LuaScriptLoadStatus left, LuaScriptLoadStatus right) =>
			left.State == right.State
			&& left.IsNative == right.IsNative
			&& left.BlockedReason == right.BlockedReason
			&& left.LastAttempt == right.LastAttempt
			&& string.Equals(left.DependencyEntry, right.DependencyEntry, StringComparison.Ordinal)
			&& string.Equals(left.ExceptionType, right.ExceptionType, StringComparison.Ordinal)
			&& string.Equals(left.ExceptionMessage, right.ExceptionMessage, StringComparison.Ordinal)
			&& left.DependencyChain.SequenceEqual(right.DependencyChain, StringComparer.Ordinal);

		/// <summary>
		/// Everything that makes the Lua world of one script differ from another version of itself.
		/// </summary>
		private readonly record struct LuaScriptProjection(
			string Namespace,
			string Body,
			string? Manuals,
			string Dependencies,
			string OptionalDependencies,
			string ParamsSignature);

		private static LuaScriptProjection BuildProjection(LuaScriptInfo script) =>
			new(
				script.Namespace ?? string.Empty,
				script.Body,
				script.Manuals,
				string.Join('\n', script.Dependencies),
				string.Join('\n', script.OptionalDependencies),
				script.ResolveParams()?.ToJsonNode()?.ToJsonString() ?? string.Empty);

		/// <summary>
		/// Describes which parts of the projection changed, for the reload line in the log.
		/// </summary>
		private static string DescribeDifference(LuaScriptProjection before, LuaScriptProjection after)
		{
			var parts = new List<string>();
			if (!string.Equals(before.Namespace, after.Namespace, StringComparison.Ordinal))
				parts.Add("namespace");
			if (!string.Equals(before.Body, after.Body, StringComparison.Ordinal))
				parts.Add("body");
			if (!string.Equals(before.Manuals, after.Manuals, StringComparison.Ordinal))
				parts.Add("manuals");
			if (!string.Equals(before.Dependencies, after.Dependencies, StringComparison.Ordinal))
				parts.Add("dependencies");
			if (!string.Equals(before.OptionalDependencies, after.OptionalDependencies, StringComparison.Ordinal))
				parts.Add("optional-dependencies");
			if (!string.Equals(before.ParamsSignature, after.ParamsSignature, StringComparison.Ordinal))
				parts.Add("params");

			return parts.Count == 0 ? "unknown" : string.Join(", ", parts);
		}

		private static string DescribeCleanup(LuaScriptCleanup? cleanup) => cleanup switch
		{
			null => "none",
			{ BeforeUpdate: not null, BeforeDisable: not null } => "before_update+before_disable",
			{ BeforeUpdate: not null } => "before_update only",
			_ => "before_disable only"
		};

		private static string DescribeRole(LuaScriptCleanup? cleanup, bool willExist) =>
			(willExist ? cleanup?.BeforeUpdate : cleanup?.BeforeDisable) is null
				? "none"
				: willExist ? "before_update" : "before_disable";

		/// <summary>
		/// What is currently applied to the Lua state for one script key.
		/// </summary>
		private sealed class AppliedScript(LuaScriptInfo script, LuaScriptProjection projection, LuaScriptCleanup? cleanup)
		{
			public LuaScriptInfo Script { get; set; } = script;

			public LuaScriptProjection Projection { get; } = projection;

			public LuaScriptCleanup? Cleanup { get; } = cleanup;
		}
	}
}
