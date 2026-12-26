using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.Scripting.Lua;
using LLMDesktopAssistant.Scripting.Lua.API;
using Microsoft.Extensions.DependencyInjection;

namespace LLMDesktopAssistant.Tests.Scripting
{
	/// <summary>
	/// Drives the discovery helpers of <see cref="LuaApiMeta"/> through a real Lua service: the answers come from the
	/// scripts the tree loaded and the manuals they attached to their namespaces.
	/// </summary>
	public class LuaApiMetaTests
	{
		private sealed class FakeCollector(AddonSet<LuaScriptInfo> set) : IAddonSetCollector<LuaScriptInfo>
		{
			public AddonSet<LuaScriptInfo> GetAvailableAddons() => set;

			public AddonSet<LuaScriptInfo> GetAddonsForChat() => set;

			public AddonSet<LuaScriptInfo> GetAddonsForAgent(ChatAgentDescriptor agent) => set;
		}

		private static LuaScriptInfo Script(string name, string ns, string body, string? manuals = null) => new()
		{
			Name = name,
			Namespace = ns,
			Enabled = true,
			IsNative = false,
			Manuals = manuals,
			Loader = (globals, table, lua) =>
				{
					globals["_NS"] = (LuaValue?)table ?? LuaValue.Nil;
					try
					{
						lua.Execute(body);
					}
					finally
					{
						globals.Remove("_NS");
					}

					return null;
				}
		};

		private static (ServiceProvider Provider, LuaService Lua) CreateRuntime()
		{
			ServiceProvider? provider = null;

			var set = new AddonSet<LuaScriptInfo>([
				Script("alpha", "alpha", "_NS.value = 1", "alpha docs"),
				Script("beta", "shared", "_NS.value = 1", "beta docs"),
				Script("delta", "shared", "_NS.other = 2"),
				new LuaScriptInfo
				{
					Name = "meta",
					Namespace = string.Empty,
					Enabled = true,
					IsNative = true,
					IsFixed = true,
					Loader = (globals, ns, lua) => new LuaApiMeta(provider!).Populate(globals, ns!, lua)
				}
			]);

			var services = new ServiceCollection();
			services.AddSingleton<IAddonSetCollector<LuaScriptInfo>>(new FakeCollector(set));
			services.AddSingleton(services => new LuaService(
				services.GetRequiredService<IAddonSetCollector<LuaScriptInfo>>(), services));

			provider = services.BuildServiceProvider();
			return (provider, provider.GetRequiredService<LuaService>());
		}

		[Fact]
		public async Task Namespaces_ReturnsATableByDefault()
		{
			var (provider, lua) = CreateRuntime();
			using var _ = provider;

			var result = await lua.ExecuteAsync("""
				local namespaces = namespaces()
				local found = {}
				for index = 1, #namespaces do found[namespaces[index]] = true end
				return type(namespaces), namespaces[1], found["alpha"] == true, found["shared"] == true
				""");

			Assert.Equal("table", result[0].Str());
			Assert.Equal("_G", result[1].Str());
			Assert.True(result[2].Bool());
			Assert.True(result[3].Bool());
		}

		[Fact]
		public async Task Namespaces_WithStringMode_ReturnsOneLinePerNamespace()
		{
			var (provider, lua) = CreateRuntime();
			using var _ = provider;

			var result = await lua.ExecuteAsync("""return namespaces("string")""");

			var lines = result[0].Str().ReplaceLineEndings("\n");
			Assert.Equal("_G", lines.Split('\n')[0]);
			Assert.Contains("\nalpha\n", lines, StringComparison.Ordinal);
			Assert.Contains("\nshared\n", lines, StringComparison.Ordinal);
		}

		[Fact]
		public async Task Owners_ListsEveryScriptPublishingIntoTheNamespace()
		{
			var (provider, lua) = CreateRuntime();
			using var _ = provider;

			var result = await lua.ExecuteAsync("""
				local owners = owners("shared")
				return #owners, owners[1], owners[2]
				""");

			Assert.Equal(2d, result[0].Number());
			Assert.Equal("beta", result[1].Str());
			Assert.Equal("delta", result[2].Str());
		}

		[Fact]
		public async Task Owners_ReturnsNilForAnUnknownNamespace()
		{
			var (provider, lua) = CreateRuntime();
			using var _ = provider;

			var result = await lua.ExecuteAsync("""return owners("nope")""");

			Assert.Equal(LuaType.Nil, result[0].Type);
		}

		[Fact]
		public async Task Owners_AcceptsTheNamespaceTable()
		{
			var (provider, lua) = CreateRuntime();
			using var _ = provider;

			var result = await lua.ExecuteAsync("""
				local owners = owners(alpha)
				return #owners, owners[1]
				""");

			Assert.Equal(1d, result[0].Number());
			Assert.Equal("alpha", result[1].Str());
		}

		[Fact]
		public async Task Manuals_ReturnsTheManualsOfTheOwnerWithoutAnyHeading()
		{
			var (provider, lua) = CreateRuntime();
			using var _ = provider;

			var result = await lua.ExecuteAsync("""return manuals("alpha")""");

			Assert.Equal("alpha docs", result[0].Str());
		}

		[Fact]
		public async Task Manuals_ReturnsNilForAnOwnerWithoutManualsAndForAnUnknownOwner()
		{
			var (provider, lua) = CreateRuntime();
			using var _ = provider;

			var result = await lua.ExecuteAsync("""return manuals("delta"), manuals("nope")""");

			Assert.Equal(LuaType.Nil, result[0].Type);
			Assert.Equal(LuaType.Nil, result[1].Type);
		}

		[Fact]
		public async Task Manuals_RejectsASecondArgument()
		{
			var (provider, lua) = CreateRuntime();
			using var _ = provider;

			var result = await lua.ExecuteAsync("""
				local ok, err = pcall(manuals, "alpha", "beta")
				return ok, tostring(err)
				""");

			Assert.False(result[0].Bool());
			Assert.Contains("only one owner name", result[1].Str(), StringComparison.Ordinal);
		}

		[Fact]
		public async Task PrintNamespaceManuals_DumpsTheManualsOfTheNamespace()
		{
			var (provider, lua) = CreateRuntime();
			using var _ = provider;

			var result = await lua.ExecuteAsync("""
				return print_namespace_manuals("shared"), print_namespace_manuals(alpha)
				""");

			Assert.Equal("--- Manuals for namespace 'shared' ---\n\nbeta docs", result[0].Str().ReplaceLineEndings("\n"));
			Assert.Equal("--- Manuals for namespace 'alpha' ---\n\nalpha docs", result[1].Str().ReplaceLineEndings("\n"));
		}

		[Fact]
		public async Task IsAvailable_ReportsWhetherTheScriptIsLoaded()
		{
			var (provider, lua) = CreateRuntime();
			using var _ = provider;

			var result = await lua.ExecuteAsync("""return is_available("delta"), is_available("nope")""");

			Assert.True(result[0].Bool());
			Assert.False(result[1].Bool());
		}
	}
}
