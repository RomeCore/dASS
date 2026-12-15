using System.Collections.Immutable;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Scripting.Lua;

namespace LLMDesktopAssistant.Tests.Scripting
{
	/// <summary>
	/// The load plan: hard dependencies first, cycles collapsed and ordered by <c>(Order, Name, Key)</c>, missing
	/// dependencies blocking the script and its dependents, and optional dependencies only ever pulling a script
	/// earlier.
	/// </summary>
	public class LuaScriptLoadPlanTests
	{
		private static LuaScriptInfo Script(string name, string? ns = null, int order = 0,
			string[]? dependencies = null, string[]? optionalDependencies = null, bool isNative = false,
			string? version = null) =>
			new()
			{
				Name = name,
				Namespace = ns,
				Order = order,
				Enabled = true,
				IsNative = isNative,
				Metadata = version is null
					? []
					: new Dictionary<AddonMetadataType, string> { [AddonMetadataType.Version] = version }
						.ToImmutableDictionary(),
				Dependencies = [.. (dependencies ?? []).Select(AddonDependency.Parse)],
				OptionalDependencies = [.. (optionalDependencies ?? []).Select(AddonDependency.Parse)]
			};

		[Fact]
		public void Dependency_IsLoadedBeforeItsDependent()
		{
			var plan = LuaScriptLoadPlan.Build([
				Script("uses", ns: "uses", dependencies: ["base"]),
				Script("base", ns: "base")
			]);

			Assert.Equal(["base", "uses"], plan.Order);
			Assert.Empty(plan.Blocked);
		}

		[Fact]
		public void NamespaceDependency_PullsEveryScriptPublishingIntoIt()
		{
			var plan = LuaScriptLoadPlan.Build([
				Script("app", dependencies: ["ns$lib"]),
				Script("first", ns: "lib"),
				Script("second", ns: "lib")
			]);

			var order = plan.Order.ToList();
			Assert.True(order.IndexOf("first") < order.IndexOf("app"));
			Assert.True(order.IndexOf("second") < order.IndexOf("app"));
			Assert.Empty(plan.Blocked);
		}

		[Fact]
		public void Cycle_IsGroupedAndReportedInOrderThenName()
		{
			var plan = LuaScriptLoadPlan.Build([
				Script("a", order: 2, dependencies: ["b"]),
				Script("b", order: 1, dependencies: ["a"])
			]);

			Assert.Single(plan.Cycles);
			Assert.Equal(["b", "a"], plan.Cycles[0]);
			Assert.Equal(["b", "a"], plan.Order);
			Assert.Empty(plan.Blocked);
		}

		[Fact]
		public void MissingDependency_BlocksTheScriptAndItsDependents()
		{
			var plan = LuaScriptLoadPlan.Build([
				Script("app", dependencies: ["library"]),
				Script("library", dependencies: ["nope"])
			]);

			Assert.Contains("library", plan.Blocked);
			Assert.Contains("app", plan.Blocked);
			Assert.Equal("nope", plan.MissingDependencies["library"].DependencyName);
			Assert.Equal("library", plan.MissingDependencies["app"].DependencyName);
		}

		[Fact]
		public void OptionalDependency_IsLoadedFirst()
		{
			var plan = LuaScriptLoadPlan.Build([
				Script("a", optionalDependencies: ["z"]),
				Script("z")
			]);

			Assert.Equal(["z", "a"], plan.Order);
		}

		[Fact]
		public void OptionalDependency_NeverBlocksAndNeverCycles()
		{
			var plan = LuaScriptLoadPlan.Build([
				Script("a", optionalDependencies: ["missing", "b"]),
				Script("b", optionalDependencies: ["a"])
			]);

			Assert.Empty(plan.Blocked);
			Assert.Equal(2, plan.Order.Count);
			Assert.Empty(plan.Cycles);
		}

		[Fact]
		public void NativeApiParts_AreLoadedBeforeFileScripts()
		{
			var plan = LuaScriptLoadPlan.Build([
				Script("llmcost", ns: "llmcost"),
				Script("store", ns: "store", isNative: true),
				Script("tree-base", ns: "treebase", isNative: true)
			]);

			// `store` sorts after `llmcost`, and llmcost reads it while loading.
			Assert.Equal(["store", "tree-base", "llmcost"], plan.Order);
		}

		[Fact]
		public void NativeApiPart_StillFollowsItsDependency()
		{
			var plan = LuaScriptLoadPlan.Build([
				Script("api", ns: "api", dependencies: ["lib"], isNative: true),
				Script("lib")
			]);

			Assert.Equal(["lib", "api"], plan.Order);
		}

		[Fact]
		public void ScriptsWithoutDependencies_KeepTheSetOrder()
		{
			var plan = LuaScriptLoadPlan.Build([
				Script("one"),
				Script("two"),
				Script("three")
			]);

			Assert.Equal(["one", "two", "three"], plan.Order);
		}

		[Fact]
		public void NamespaceDependency_DoesNotCoverChildNamespaces()
		{
			var plan = LuaScriptLoadPlan.Build([
				Script("base", ns: "git"),
				Script("deep", ns: "git.repo"),
				Script("app", dependencies: ["ns$git"])
			]);

			// `ns$git` is exact: it covers the git namespace, not git.repo.
			Assert.Equal(["base"], plan.Dependencies["app"]);
			Assert.Empty(plan.Dependencies["deep"]);
			Assert.Empty(plan.Blocked);
		}

		[Fact]
		public void DependencyOnItsOwnNamespace_IsDroppedSilently()
		{
			var plan = LuaScriptLoadPlan.Build([Script("gitlib", ns: "git", dependencies: ["ns$git"])]);

			Assert.Empty(plan.Dependencies["gitlib"]);
			Assert.Empty(plan.Blocked);
			Assert.Empty(plan.Cycles);
		}

		[Fact]
		public void VersionRestriction_AcceptsMatchingDependency()
		{
			var plan = LuaScriptLoadPlan.Build([
				Script("app", dependencies: ["base >=1.0.0"]),
				Script("base", version: "1.2.0")
			]);

			Assert.Equal(["base", "app"], plan.Order);
			Assert.Empty(plan.Blocked);
		}

		[Fact]
		public void VersionRestriction_BlocksOnMismatchAndKeepsTheEntry()
		{
			var plan = LuaScriptLoadPlan.Build([
				Script("app", dependencies: ["base >=2.0.0"]),
				Script("base", version: "1.2.0")
			]);

			Assert.Contains("app", plan.Blocked);
			Assert.DoesNotContain("base", plan.Blocked);
			var entry = plan.MissingDependencies["app"];
			Assert.Equal("base", entry.DependencyName);
			Assert.NotNull(entry.VersionRestrictions);
		}

		[Fact]
		public void VersionRestriction_RejectsDependencyWithoutVersion()
		{
			var plan = LuaScriptLoadPlan.Build([
				Script("app", dependencies: ["base >=1.0.0"]),
				Script("base")
			]);

			Assert.Contains("app", plan.Blocked);
		}

		[Fact]
		public void VersionRestriction_FiltersNamespaceCandidates()
		{
			var plan = LuaScriptLoadPlan.Build([
				Script("app", dependencies: ["ns$lib >=2.0.0"]),
				Script("old", ns: "lib", version: "1.0.0"),
				Script("new", ns: "lib", version: "2.1.0")
			]);

			Assert.Equal(["new"], plan.Dependencies["app"]);
			Assert.Empty(plan.Blocked);
		}

		[Fact]
		public void OptionalDependency_VersionMismatchIsIgnored()
		{
			var plan = LuaScriptLoadPlan.Build([
				Script("app", optionalDependencies: ["base >=2.0.0"]),
				Script("base", version: "1.0.0")
			]);

			Assert.Empty(plan.Blocked);
			Assert.Empty(plan.Dependencies["app"]);
			Assert.DoesNotContain("base", plan.AffectedDependencies["app"]);
		}
	}
}
