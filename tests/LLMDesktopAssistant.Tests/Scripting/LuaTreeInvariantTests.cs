using AsyncLua.Values;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.Scripting.Lua;
using Microsoft.Extensions.DependencyInjection;

namespace LLMDesktopAssistant.Tests.Scripting
{
	/// <summary>
	/// The invariants of the script tree, played as one set with the same shapes as the <c>lua-tree-test</c> pack:
	/// dependencies load first, a cycle is grouped by <c>Order</c>, a blocked script never runs, a shared namespace
	/// keeps the contributions of both scripts, an unchanged script is not reloaded and a move is not a reload.
	/// </summary>
	public class LuaTreeInvariantTests
	{
		private const string BaseBody = "_NS.value = 41 _NS.plus = function(n) return n + 1 end";

		private sealed class FakeCollector(AddonSet<LuaScriptInfo> set) : IAddonSetCollector<LuaScriptInfo>
		{
			public AddonSet<LuaScriptInfo> GetAvailableAddons() => set;

			public AddonSet<LuaScriptInfo> GetAddonsForChat() => set;

			public AddonSet<LuaScriptInfo> GetAddonsForAgent(ChatAgentDescriptor agent) => set;
		}

		private static LuaScriptInfo Script(string name, string? ns, string body, List<string> log,
			string[]? dependencies = null, string[]? optionalDependencies = null, int order = 0, string? path = null)
		{
			return new LuaScriptInfo
			{
				Name = name,
				Namespace = ns,
				Order = order,
				Path = path,
				Enabled = true,
				IsNative = false,
				Body = body,
				Dependencies = [.. (dependencies ?? []).Select(AddonDependency.Parse)],
				OptionalDependencies = [.. (optionalDependencies ?? []).Select(AddonDependency.Parse)],
				Loader = (globals, table, lua) =>
					{
						log.Add($"load:{name}");
						globals["_NS"] = (LuaValue?)table ?? LuaNil.Instance;
						try
						{
							lua.Execute(body);
						}
						finally
						{
							globals.Remove("_NS");
						}

						return new LuaScriptCleanup(
							_ => log.Add($"update:{name}"),
							_ => log.Add($"disable:{name}"));
					}
			};
		}

		private static AddonSet<LuaScriptInfo> Tree(List<string> log) => new([
			Script("tree-base", "treebase", BaseBody, log),
			Script("tree-uses", "treeuses", "_NS.answer = treebase.plus(treebase.value)", log,
				dependencies: ["ns$treebase"]),
			Script("tree-optional", "treeoptional", "_NS.present = treebase ~= nil", log,
				optionalDependencies: ["ns$treebase"]),
			Script("tree-cycle-a", "treecyclea", "_NS.marker = 'a'", log, dependencies: ["tree-cycle-b"], order: 20),
			Script("tree-cycle-b", "treecycleb", "_NS.marker = 'b'", log, dependencies: ["tree-cycle-a"], order: 10),
			Script("tree-blocked", "treeblocked", "_NS.never = true", log, dependencies: ["tree-does-not-exist"]),
			Script("tree-shared-x", "treeshared", "_NS.alpha = 'x'", log),
			Script("tree-shared-y", "treeshared", "_NS.beta = 'y'", log),
			Script("tree-undeclared-reader", "treeundeclared", "_NS.picked = treebase.value", log)
		]);

		private static LuaService CreateService(AddonSet<LuaScriptInfo> set) =>
			new(new FakeCollector(set), new ServiceCollection().BuildServiceProvider());

		private static LuaValue Run(LuaService service, string code) => service.GetState().Execute(code)[0];

		[Fact]
		public void Dependency_LoadsBeforeItsDependent()
		{
			var log = new List<string>();
			var set = Tree(log);
			using var service = CreateService(set);

			Assert.True(log.IndexOf("load:tree-base") < log.IndexOf("load:tree-uses"));
			Assert.Equal(42.0, Assert.IsType<LuaNumber>(Run(service, "return treeuses.answer")).Value);
		}

		[Fact]
		public void OptionalDependency_LoadsBeforeItsTarget()
		{
			var log = new List<string>();
			var set = Tree(log);
			using var service = CreateService(set);

			Assert.True(log.IndexOf("load:tree-base") < log.IndexOf("load:tree-optional"));
			Assert.Equal(41.0, Assert.IsType<LuaNumber>(Run(service, "return treeoptional.present and treebase.value or 0")).Value);
		}

		[Fact]
		public void Cycle_IsGroupedInOrderThenName()
		{
			var log = new List<string>();
			var set = Tree(log);
			using var service = CreateService(set);

			var first = log.IndexOf("load:tree-cycle-b");
			Assert.True(first >= 0);
			Assert.Equal("load:tree-cycle-a", log[first + 1]);
		}

		[Fact]
		public void BlockedScript_NeverLoads()
		{
			var log = new List<string>();
			var set = Tree(log);
			using var service = CreateService(set);

			Assert.DoesNotContain("load:tree-blocked", log);
			Assert.Same(LuaNil.Instance, Run(service, "return treeblocked"));
		}

		[Fact]
		public void SharedNamespace_HoldsBothContributions()
		{
			var log = new List<string>();
			var set = Tree(log);
			using var service = CreateService(set);

			var values = service.GetState().Execute("return treeshared.alpha, treeshared.beta, #treeshared");
			Assert.Equal("x", Assert.IsType<LuaString>(values[0]).Value);
			Assert.Equal("y", Assert.IsType<LuaString>(values[1]).Value);
			Assert.Equal(2.0, Assert.IsType<LuaNumber>(values[2]).Value);
		}

		[Fact]
		public void UnloadingOneContributor_KeepsTheOther()
		{
			var log = new List<string>();
			var set = Tree(log);
			using var service = CreateService(set);
			log.Clear();

			set.Remove("tree-shared-x");
			service.Scripts.ReconcileNow();

			Assert.Equal(new[] { "disable:tree-shared-x" }, log);
			Assert.Same(LuaNil.Instance, Run(service, "return treeshared.alpha"));
			Assert.Equal("y", Assert.IsType<LuaString>(Run(service, "return treeshared.beta")).Value);
		}

		[Fact]
		public void Move_WithTheSameBody_IsNotAReload()
		{
			var log = new List<string>();
			var set = new AddonSet<LuaScriptInfo>([
				Script("mover", "moverns", "_NS.value = 1", log, path: "first/mover.lua")
			]);
			using var service = CreateService(set);
			log.Clear();

			set.Upsert(Script("mover", "moverns", "_NS.value = 1", log, path: "second/mover.lua"));
			service.Scripts.ReconcileNow();

			Assert.Empty(log);
			Assert.Equal(1.0, Assert.IsType<LuaNumber>(Run(service, "return moverns.value")).Value);
		}

		[Fact]
		public void EditingADependency_ReloadsTheDependentThatDeclaredIt()
		{
			var log = new List<string>();
			var set = Tree(log);
			using var service = CreateService(set);
			log.Clear();

			set.Upsert(Script("tree-base", "treebase", "_NS.value = 100 _NS.plus = function(n) return n + 1 end", log));
			service.Scripts.ReconcileNow();

			Assert.Equal(
				new[] { "update:tree-uses", "update:tree-optional", "update:tree-base", "load:tree-base", "load:tree-optional", "load:tree-uses" },
				log);
			Assert.Equal(101.0, Assert.IsType<LuaNumber>(Run(service, "return treeuses.answer")).Value);
		}
	}
}
