using LLMDesktopAssistant.Addons;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The load order of the effective script set, plus who cannot be loaded because a dependency does not exist.
	/// </summary>
	/// <remarks>
	/// An entry of <see cref="LuaScriptInfo.Dependencies"/> is a script key (or name/alias) or <c>ns$namespace</c>,
	/// which stands for every script publishing into that exact namespace. A version restriction filters the
	/// candidates down to the scripts whose version satisfies it, so a mismatch blocks just like a missing target. Native API parts are
	/// loaded before the file scripts, then hard dependencies before their dependents; a component that depends on itself through a
	/// cycle is collapsed and ordered by <c>(Order, Name, Key)</c>, and the component is reported in <see cref="Cycles"/>.
	/// <see cref="LuaScriptInfo.OptionalDependencies"/> only pulls a script earlier when that does not break the order
	/// the hard edges already impose, and never blocks anything.
	/// </remarks>
	public sealed class LuaScriptLoadPlan
	{
		private const string NamespacePrefix = "ns$";

		private LuaScriptLoadPlan(IReadOnlyList<string> order, IReadOnlySet<string> blocked,
			IReadOnlyDictionary<string, AddonDependency> missingDependencies,
			IReadOnlyDictionary<string, AddonDependency> directMissingDependencies,
			IReadOnlyDictionary<string, IReadOnlyList<string>> dependencies,
			IReadOnlyDictionary<string, IReadOnlyList<string>> affectedDependencies,
			IReadOnlyList<IReadOnlyList<string>> cycles)
		{
			Order = order;
			Blocked = blocked;
			MissingDependencies = missingDependencies;
			DirectMissingDependencies = directMissingDependencies;
			Dependencies = dependencies;
			AffectedDependencies = affectedDependencies;
			Cycles = cycles;
		}

		/// <summary>
		/// Gets the keys in load order: dependencies before their dependents, and the members of one cycle grouped
		/// together in <c>(Order, Name, Key)</c> order.
		/// </summary>
		public IReadOnlyList<string> Order { get; }

		/// <summary>
		/// Gets the keys that cannot be loaded because a hard dependency is missing or is itself blocked.
		/// </summary>
		public IReadOnlySet<string> Blocked { get; }

		/// <summary>
		/// Gets, per blocked key, the dependency that is to blame: the declared entry for a direct miss or the
		/// culprit script key for a propagated block.
		/// </summary>
		public IReadOnlyDictionary<string, AddonDependency> MissingDependencies { get; }

		/// <summary>
		/// Gets, per directly blocked key, the declared dependency entry that could not be resolved.
		/// </summary>
		internal IReadOnlyDictionary<string, AddonDependency> DirectMissingDependencies { get; }

		/// <summary>
		/// Gets the resolved hard dependencies of every key, used to find the dependents of a changed script.
		/// </summary>
		public IReadOnlyDictionary<string, IReadOnlyList<string>> Dependencies { get; }

		/// <summary>
		/// Gets the dependencies that make a script stale when the target changes: the hard ones plus the optional
		/// ones the author declared, since an optional reader still captured whatever it read while loading.
		/// </summary>
		public IReadOnlyDictionary<string, IReadOnlyList<string>> AffectedDependencies { get; }

		/// <summary>
		/// Gets the cycles that were collapsed, each as its member keys in load order.
		/// </summary>
		public IReadOnlyList<IReadOnlyList<string>> Cycles { get; }

		/// <summary>
		/// Builds the plan for the specified effective scripts.
		/// </summary>
		public static LuaScriptLoadPlan Build(IReadOnlyCollection<LuaScriptInfo> scripts)
		{
			var byKey = scripts.ToDictionary(script => script.Key, StringComparer.Ordinal);

			var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			var byNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);
			foreach (var script in scripts)
			{
				byName[script.Name] = script.Key;
				foreach (var alias in script.Aliases)
					byName[alias] = script.Key;

				var ns = script.Namespace ?? string.Empty;
				if (!byNamespace.TryGetValue(ns, out var members))
					byNamespace[ns] = members = [];
				members.Add(script.Key);
			}

			List<string> Resolve(AddonDependency entry)
			{
				var name = entry.DependencyName;
				List<string> candidates;
				if (name.StartsWith(NamespacePrefix, StringComparison.Ordinal))
					candidates = byNamespace.GetValueOrDefault(name[NamespacePrefix.Length..]) ?? [];
				else if (byKey.ContainsKey(name))
					candidates = [name];
				else
					candidates = byName.TryGetValue(name, out var key) ? [key] : [];

				if (entry.VersionRestrictions is not null)
					candidates = candidates.Where(key => MatchesVersion(byKey[key], entry)).ToList();

				return candidates;
			}

			var hard = new Dictionary<string, List<string>>(StringComparer.Ordinal);
			var soft = new Dictionary<string, List<string>>(StringComparer.Ordinal);
			var missing = new Dictionary<string, AddonDependency>(StringComparer.Ordinal);

			foreach (var script in scripts)
			{
				var hardDeps = new List<string>();
				foreach (var entry in script.Dependencies)
				{
					var resolved = Resolve(entry);
					if (resolved.Count == 0)
					{
						missing[script.Key] = entry;
						continue;
					}

					hardDeps.AddRange(resolved);
				}

				hard[script.Key] = hardDeps.Where(key => key != script.Key).Distinct().ToList();

				var optionalDeps = new List<string>();
				foreach (var entry in script.OptionalDependencies)
					optionalDeps.AddRange(Resolve(entry));

				soft[script.Key] = optionalDeps
					.Where(key => key != script.Key && !hard[script.Key].Contains(key))
					.Distinct()
					.ToList();
			}

			var blocked = new HashSet<string>(missing.Keys, StringComparer.Ordinal);
			var blockedBy = new Dictionary<string, AddonDependency>(missing, StringComparer.Ordinal);
			bool grew;
			do
			{
				grew = false;
				foreach (var script in scripts)
				{
					if (blocked.Contains(script.Key))
						continue;

					var culprit = hard[script.Key].FirstOrDefault(dependency => blocked.Contains(dependency));
					if (culprit is null)
						continue;

					blocked.Add(script.Key);
					blockedBy[script.Key] = new AddonDependency(culprit, null);
					grew = true;
				}
			} while (grew);

			var order = OrderByComponents(scripts, byKey, hard, soft, out var cycles);
			var dependencies = hard.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)pair.Value,
				StringComparer.Ordinal);
			var affectedDependencies = hard.ToDictionary(pair => pair.Key,
				pair => (IReadOnlyList<string>)[.. pair.Value, .. soft[pair.Key]], StringComparer.Ordinal);
			return new LuaScriptLoadPlan(order, blocked, blockedBy, missing, dependencies, affectedDependencies, cycles);
		}

		/// <summary>
		/// Determines whether the script's version satisfies the dependency's version restrictions.
		/// </summary>
		/// <param name="script">The candidate script to check.</param>
		/// <param name="dependency">The declared dependency carrying the restrictions.</param>
		/// <returns>True when the dependency has no restrictions or the script's version is allowed.</returns>
		internal static bool MatchesVersion(LuaScriptInfo script, AddonDependency dependency) =>
			dependency.VersionRestrictions is null
			|| (script.Version is { } version && dependency.VersionRestrictions.IsVersionAllowed(version));

		/// <summary>
		/// Collapses the hard-edge cycles into components and walks them so that a dependency is always emitted
		/// before its dependent, with the members of one component ordered by <c>(Order, Name, Key)</c>.
		/// </summary>
		private static List<string> OrderByComponents(IReadOnlyCollection<LuaScriptInfo> scripts,
			IReadOnlyDictionary<string, LuaScriptInfo> byKey,
			IReadOnlyDictionary<string, List<string>> hard,
			IReadOnlyDictionary<string, List<string>> soft,
			out List<IReadOnlyList<string>> cycles)
		{
			// API parts first: a file script reads `store` or `dass` at load without declaring an edge to it.
			var keys = scripts
				.OrderBy(script => script.IsNative ? 0 : 1)
				.Select(script => script.Key)
				.ToList();
			var index = new Dictionary<string, int>(StringComparer.Ordinal);
			var low = new Dictionary<string, int>(StringComparer.Ordinal);
			var onStack = new HashSet<string>(StringComparer.Ordinal);
			var stack = new Stack<string>();
			var components = new List<List<string>>();
			var foundCycles = new List<IReadOnlyList<string>>();

			var counter = 0;

			// Tarjan, iterative over an explicit work list so a deeply chained set cannot blow the CLR stack.
			foreach (var root in keys)
			{
				if (index.ContainsKey(root))
					continue;

				var work = new Stack<(string Key, int NextDependency)>();
				work.Push((root, 0));
				index[root] = low[root] = counter++;
				stack.Push(root);
				onStack.Add(root);

				while (work.Count > 0)
				{
					var (key, next) = work.Pop();
					var deps = hard[key];

					if (next < deps.Count)
					{
						work.Push((key, next + 1));
						var dependency = deps[next];
						if (!index.ContainsKey(dependency))
						{
							index[dependency] = low[dependency] = counter++;
							stack.Push(dependency);
							onStack.Add(dependency);
							work.Push((dependency, 0));
						}
						else if (onStack.Contains(dependency))
						{
							low[key] = Math.Min(low[key], index[dependency]);
						}

						continue;
					}

					if (low[key] == index[key])
					{
						var component = new List<string>();
						string member;
						do
						{
							member = stack.Pop();
							onStack.Remove(member);
							component.Add(member);
						} while (!string.Equals(member, key, StringComparison.Ordinal));

						components.Add(component);
					}

					if (work.Count > 0)
					{
						var parent = work.Peek();
						low[parent.Key] = Math.Min(low[parent.Key], low[key]);
					}
				}
			}

			var componentOf = new Dictionary<string, int>(StringComparer.Ordinal);
			for (var i = 0; i < components.Count; i++)
				foreach (var key in components[i])
					componentOf[key] = i;

			// Post-order over the condensation: dependencies first. A soft edge that would close a cycle is dropped,
			// since the hard edges have already been collapsed and nothing else may block the walk.
			var visited = new bool[components.Count];
			var onPath = new bool[components.Count];
			var ordered = new List<int>(components.Count);

			void Visit(int component)
			{
				if (visited[component] || onPath[component])
					return;

				onPath[component] = true;

				var hardNeighbours = components[component]
					.SelectMany(member => hard[member])
					.Select(key => componentOf[key])
					.Where(other => other != component)
					.Distinct()
					.Order();
				foreach (var neighbour in hardNeighbours)
					Visit(neighbour);

				var softNeighbours = components[component]
					.SelectMany(member => soft[member])
					.Select(key => componentOf[key])
					.Where(other => other != component)
					.Distinct()
					.Order();
				foreach (var neighbour in softNeighbours)
					Visit(neighbour);

				onPath[component] = false;
				visited[component] = true;
				ordered.Add(component);

				if (components[component].Count > 1)
					foundCycles.Add([.. components[component]
						.OrderBy(k => byKey[k].Order)
						.ThenBy(k => byKey[k].Name, StringComparer.Ordinal)]);
			}

			for (var component = 0; component < components.Count; component++)
				Visit(component);

			cycles = [.. foundCycles.OrderBy(cycle => cycle[0], StringComparer.Ordinal)];

			return [.. ordered.SelectMany(component => components[component]
				.OrderBy(k => byKey[k].Order)
				.ThenBy(k => byKey[k].Name, StringComparer.Ordinal))];
		}
	}
}
