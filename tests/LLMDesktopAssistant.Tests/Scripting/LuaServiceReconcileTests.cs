using System.Collections.Immutable;
using AsyncLua.Values;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.Scripting.Lua;
using Microsoft.Extensions.DependencyInjection;

namespace LLMDesktopAssistant.Tests.Scripting
{
	/// <summary>
	/// Partial reloads: an addon change is diffed against what is already applied, so only the changed script and
	/// the scripts that depend on it are torn down and loaded again, in dependency order.
	/// </summary>
	public class LuaServiceReconcileTests
	{
		private sealed class FakeCollector(AddonSet<LuaScriptInfo> set) : IAddonSetCollector<LuaScriptInfo>
		{
			public AddonSet<LuaScriptInfo> GetAvailableAddons() => set;

			public AddonSet<LuaScriptInfo> GetAddonsForChat() => set;

			public AddonSet<LuaScriptInfo> GetAddonsForAgent(ChatAgentDescriptor agent) => set;
		}

		private static LuaScriptInfo Script(string name, string? ns, string body, List<string> log,
			string[]? dependencies = null, string? manuals = null, int order = 0)
		{
			return new LuaScriptInfo
			{
				Name = name,
				Namespace = ns,
				Order = order,
				Enabled = true,
				IsNative = false,
				Body = body,
				Manuals = manuals,
				Dependencies = [.. (dependencies ?? []).Select(AddonDependency.Parse)],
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

		[Fact]
		public void AddingAScript_LoadsOnlyThatScript()
		{
			var log = new List<string>();
			var set = new AddonSet<LuaScriptInfo>([Script("alpha", "alpha", "_NS.x = 1", log)]);
			using var service = new LuaService(new FakeCollector(set), new ServiceCollection().BuildServiceProvider());

			set.Upsert(Script("beta", "beta", "_NS.y = 2", log));
			service.Scripts.ReconcileNow();

			Assert.Equal(new[] { "load:alpha", "load:beta" }, log);
		}

		[Fact]
		public void ChangingADependency_ReloadsTheDependentAfterIt()
		{
			var log = new List<string>();
			var set = new AddonSet<LuaScriptInfo>([
				Script("base", "base", "_NS.v = 1", log),
				Script("app", "app", "_NS.w = base.v", log, dependencies: ["base"])
			]);
			using var service = new LuaService(new FakeCollector(set), new ServiceCollection().BuildServiceProvider());
			log.Clear();

			set.Upsert(Script("base", "base", "_NS.v = 2", log));
			service.Scripts.ReconcileNow();

			Assert.Equal(new[] { "update:app", "update:base", "load:base", "load:app" }, log);
		}

		[Fact]
		public void RemovingADependency_DisablesTheDependentFirst()
		{
			var log = new List<string>();
			var set = new AddonSet<LuaScriptInfo>([
				Script("base", "base", "_NS.v = 1", log),
				Script("app", "app", "_NS.w = base.v", log, dependencies: ["base"])
			]);
			using var service = new LuaService(new FakeCollector(set), new ServiceCollection().BuildServiceProvider());
			log.Clear();

			set.Remove("base");
			service.Scripts.ReconcileNow();

			Assert.Equal(new[] { "disable:app", "disable:base" }, log);
		}

		[Fact]
		public void UnchangedScript_IsNotTouched()
		{
			var log = new List<string>();
			var set = new AddonSet<LuaScriptInfo>([
				Script("alpha", "alpha", "_NS.x = 1", log),
				Script("beta", "beta", "_NS.y = 2", log)
			]);
			using var service = new LuaService(new FakeCollector(set), new ServiceCollection().BuildServiceProvider());
			log.Clear();

			set.Upsert(Script("beta", "beta", "_NS.y = 2", log));
			service.Scripts.ReconcileNow();

			Assert.Empty(log);
		}

		[Fact]
		public void ChangingManuals_ReloadsTheScript()
		{
			var log = new List<string>();
			var set = new AddonSet<LuaScriptInfo>([
				Script("alpha", "alpha", "_NS.x = 1", log, manuals: "first")
			]);
			using var service = new LuaService(new FakeCollector(set), new ServiceCollection().BuildServiceProvider());
			log.Clear();

			set.Upsert(Script("alpha", "alpha", "_NS.x = 1", log, manuals: "second"));
			service.Scripts.ReconcileNow();

			set.Remove("alpha");
			service.Scripts.ReconcileNow();

			Assert.Equal(new[] { "update:alpha", "load:alpha", "disable:alpha" }, log);
		}

		[Fact]
		public void ChangingOrderAlone_DoesNotReload()
		{
			var log = new List<string>();
			var set = new AddonSet<LuaScriptInfo>([Script("alpha", "alpha", "_NS.x = 1", log)]);
			using var service = new LuaService(new FakeCollector(set), new ServiceCollection().BuildServiceProvider());
			log.Clear();

			set.Upsert(Script("alpha", "alpha", "_NS.x = 1", log, order: 5));
			service.Scripts.ReconcileNow();

			Assert.Empty(log);
		}

		[Fact]
		public void ReaddingAMissingDependency_LoadsTheDependentAgain()
		{
			var log = new List<string>();
			var set = new AddonSet<LuaScriptInfo>([
				Script("base", "base", "_NS.v = 1", log),
				Script("app", "app", "_NS.w = base.v", log, dependencies: ["base"])
			]);
			using var service = new LuaService(new FakeCollector(set), new ServiceCollection().BuildServiceProvider());
			log.Clear();

			set.Remove("base");
			service.Scripts.ReconcileNow();

			Assert.Equal(new[] { "disable:app", "disable:base" }, log);

			log.Clear();

			set.Upsert(Script("base", "base", "_NS.v = 1", log));
			service.Scripts.ReconcileNow();

			Assert.Equal(new[] { "load:base", "load:app" }, log);
		}
	}
}
