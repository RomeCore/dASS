using AsyncLua.Values;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.Scripting.Lua;
using Microsoft.Extensions.DependencyInjection;

namespace LLMDesktopAssistant.Tests.Scripting
{
	/// <summary>
	/// The cleanup contract: what the body returns decides which handlers exist, and a two-handler return is taken
	/// literally - <c>nil</c> in a slot means "nothing for that role".
	/// </summary>
	public class LuaScriptCleanupContractTests
	{
		private sealed class FakeCollector(AddonSet<LuaScriptInfo> set) : IAddonSetCollector<LuaScriptInfo>
		{
			public AddonSet<LuaScriptInfo> GetAvailableAddons() => set;

			public AddonSet<LuaScriptInfo> GetAddonsForChat() => set;

			public AddonSet<LuaScriptInfo> GetAddonsForAgent(ChatAgentDescriptor agent) => set;
		}

		private static LuaService CreateService() =>
			new(new FakeCollector(new AddonSet<LuaScriptInfo>()), new ServiceCollection().BuildServiceProvider());

		private static LuaScriptCleanup? Build(LuaService service, string code)
		{
			var state = service.GetState();
			return LuaScriptParser.BuildCleanup(state.Execute(code), state.Globals, null, service);
		}

		private static string Probe(LuaService service) =>
			Assert.IsType<LuaString>(service.GetState().Execute("return probe")[0]).Value;

		[Fact]
		public void NothingReturned_MeansNoHandlers()
		{
			using var service = CreateService();

			Assert.Null(Build(service, "return"));
			Assert.Null(Build(service, "return nil, nil"));
		}

		[Fact]
		public void OneHandler_ServesBothRolesWithItsOwnFlag()
		{
			using var service = CreateService();
			var cleanup = Build(service, "return function(is_disable) _G.probe = tostring(is_disable) end");

			Assert.NotNull(cleanup);
			Assert.NotNull(cleanup.BeforeUpdate);
			Assert.NotNull(cleanup.BeforeDisable);

			cleanup.BeforeUpdate!(false);
			Assert.Equal("false", Probe(service));

			cleanup.BeforeDisable!(true);
			Assert.Equal("true", Probe(service));
		}

		[Fact]
		public void TwoHandlers_KeepTheirOwnSlots_DisableOnly()
		{
			using var service = CreateService();
			var cleanup = Build(service,
				"return nil, function(is_disable) _G.probe = 'disable:' .. tostring(is_disable) end");

			Assert.NotNull(cleanup);
			Assert.Null(cleanup.BeforeUpdate);
			Assert.NotNull(cleanup.BeforeDisable);

			cleanup.BeforeDisable!(true);
			Assert.Equal("disable:true", Probe(service));
		}

		[Fact]
		public void TwoHandlers_KeepTheirOwnSlots_UpdateOnly()
		{
			using var service = CreateService();
			var cleanup = Build(service,
				"return function(is_disable) _G.probe = 'update:' .. tostring(is_disable) end, nil");

			Assert.NotNull(cleanup);
			Assert.NotNull(cleanup.BeforeUpdate);
			Assert.Null(cleanup.BeforeDisable);

			cleanup.BeforeUpdate!(false);
			Assert.Equal("update:false", Probe(service));
		}

		[Fact]
		public void NonFunctionReturn_FailsTheLoad()
		{
			using var service = CreateService();

			Assert.Throws<InvalidOperationException>(() => Build(service, "return 42"));
			Assert.Throws<InvalidOperationException>(() => Build(service, "return function() end, 'text'"));
			Assert.Throws<InvalidOperationException>(() =>
				Build(service, "return function() end, function() end, function() end"));
		}
	}
}
