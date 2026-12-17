using AsyncLua.Values;
using LLMDesktopAssistant.Addons;
using Microsoft.Extensions.DependencyInjection;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.Scripting.Lua;

namespace LLMDesktopAssistant.Tests.Scripting
{
	/// <summary>
	/// The namespace seal: values live in the store behind the metatable, a script may only publish into its own
	/// namespace, and a published value cannot be replaced afterwards by anybody.
	/// </summary>
	public class LuaServiceNamespaceTests
	{
		private sealed class FakeCollector(AddonSet<LuaScriptInfo> set) : IAddonSetCollector<LuaScriptInfo>
		{
			public AddonSet<LuaScriptInfo> GetAvailableAddons() => set;

			public AddonSet<LuaScriptInfo> GetAddonsForChat() => set;

			public AddonSet<LuaScriptInfo> GetAddonsForAgent(ChatAgentDescriptor agent) => set;
		}

		private static LuaScriptInfo Script(string name, string? ns, string body)
		{
			return new LuaScriptInfo
			{
				Name = name,
				Namespace = ns,
				Enabled = true,
				IsNative = false,
				Loader = (globals, table, lua) =>
				{
					globals["_NS"] = (LuaValue?)table ?? LuaValue.Nil;
					try
					{
						lua.Execute(body);
						return null;
					}
					finally
					{
						globals.Remove("_NS");
					}
				}
			};
		}

		private static LuaService CreateService(params LuaScriptInfo[] scripts)
		{
			var set = new AddonSet<LuaScriptInfo>(scripts);
			return new LuaService(new FakeCollector(set), new ServiceCollection().BuildServiceProvider());
		}

		private static LuaValue Run(LuaService service, string code) => service.GetState().Execute(code)[0];

		[Fact]
		public void PublishedValue_IsReadableAsANamespaceField()
		{
			using var service = CreateService(
				Script("lib", "lib", "_NS.hello = function() return 'hi' end"));

			Assert.Equal("hi", Run(service, "return lib.hello()").Str());
		}

		[Fact]
		public void NamespaceTable_StaysEmpty_BecauseValuesLiveInTheStore()
		{
			using var service = CreateService(
				Script("lib", "lib", "_NS.hello = function() return 'hi' end"));

			// next() walks the table itself, and the table carries no values - only the metatable does.
			Run(service, "return next(lib)").IsNilValue();
		}

		[Fact]
		public void PublishedValue_CannotBeReplacedAtRuntime()
		{
			using var service = CreateService(
				Script("lib", "lib", "_NS.hello = function() return 'hi' end"));

			Assert.ThrowsAny<Exception>(() => Run(service, "lib.hello = 1"));
			Assert.Equal("hi", Run(service, "return lib.hello()").Str());
		}

		[Fact]
		public void NewKey_CanBeAddedAtRuntime()
		{
			using var service = CreateService(
				Script("lib", "lib", "_NS.hello = function() return 'hi' end"));

			Assert.Equal(5.0, Run(service, "lib.extra = 5 return lib.extra").Number());
		}

		[Fact]
		public void Script_CannotWriteIntoAnotherNamespace()
		{
			using var service = CreateService(
				Script("lib", "lib", "_NS.hello = function() return 'hi' end"),
				Script("thief", "thief", "lib.stolen = 1"));

			Run(service, "return lib.stolen").IsNilValue();
		}

		[Fact]
		public void PairsAndLength_CountThePublishedValues()
		{
			using var service = CreateService(
				Script("lib", "lib", "_NS.a = 1 _NS.b = 2 _NS.c = 3"));

			Assert.Equal(3.0, Run(
				service, "local keys = {} for k in pairs(lib) do keys[#keys + 1] = k end return #keys").Number());
			Assert.Equal(3.0, Run(service, "return #lib").Number());
		}

		[Fact]
		public void NestedNamespace_IsReachableThroughItsParent()
		{
			using var service = CreateService(
				Script("deep", "a.b", "_NS.x = 7"));

			Assert.Equal(7.0, Run(service, "return a.b.x").Number());
		}

		[Fact]
		public void TwoScripts_SharingOneNamespace_CannotDefineTheSameKey()
		{
			using var service = CreateService(
				Script("first", "shared", "_NS.value = 1"),
				Script("second", "shared", "_NS.value = 2"));

			// The first publisher keeps the key; the second one fails to load and leaves nothing behind.
			Assert.Equal(1.0, Run(service, "return shared.value").Number());
		}

		[Fact]
		public void WritingAGlobalDuringLoad_IsRefused()
		{
			using var service = CreateService(Script("thief", "thief", "_G.stolen = 1"));

			Run(service, "return stolen").IsNilValue();
			// The namespace existed only for the failed load and is pruned with it.
			Run(service, "return thief").IsNilValue();
		}

		[Fact]
		public void RewritingItsOwnKeyDuringLoad_KeepsTheLastValue()
		{
			using var service = CreateService(Script("lib", "lib", "_NS.x = 1 _NS.x = 2"));

			Assert.Equal(2.0, Run(service, "return lib.x").Number());
		}

		[Fact]
		public void ReadingItsOwnKeyDuringLoad_SeesThePublishedValue()
		{
			using var service = CreateService(Script("lib", "lib", "_NS.a = 1 _NS.b = _NS.a + 1"));

			Assert.Equal(2.0, Run(service, "return lib.b").Number());
		}

		[Fact]
		public void BodyThatThrows_LeavesNothingPublished()
		{
			using var service = CreateService(Script("broken", "broken", "_NS.a = 1 error('boom')"));

			Run(service, "return broken").IsNilValue();
		}

		[Fact]
		public void RawAccess_IsRegisteredByTheRuntime_AndRespectsTheSeal()
		{
			using var service = CreateService(Script("lib", "lib", "_NS.hello = 1"));

			// The library rawget would see nothing, because the values live in the store rather than in the table.
			Assert.Equal(1.0, Run(service, "return rawget(lib, 'hello')").Number());

			// The library rawset would silently replace a published key; the replacement refuses.
			Assert.ThrowsAny<Exception>(() => Run(service, "rawset(lib, 'hello', 2)"));
			Assert.Equal(1.0, Run(service, "return lib.hello").Number());

			// A new key is still allowed at runtime, and it lands in the store like any other write.
			Assert.Equal(2.0, Run(service, "rawset(lib, 'extra', 2); return lib.extra").Number());
		}

		[Fact]
		public void RuntimeGlobalWrite_IsAllowedAndStaysUnsealed()
		{
			using var service = CreateService();
			var state = service.GetState();

			state.Execute("global probe = 1");
			Assert.Equal(1.0, state.Execute("return probe")[0].Number());

			// A runtime write is not sealed, so it can be replaced - unlike a published key.
			state.Execute("global probe = 2");
			Assert.Equal(2.0, state.Execute("return probe")[0].Number());
		}

		[Fact]
		public void DefaultLibraryMember_CannotBeReplaced()
		{
			using var service = CreateService();

			Assert.ThrowsAny<Exception>(() => Run(service, "string.format = print"));
			Assert.Equal("5", Run(service, "return string.format('%d', 5)").Str());
		}

		[Fact]
		public void DefaultLibraryMember_CannotBeReplacedThroughRawSet()
		{
			using var service = CreateService();

			Assert.ThrowsAny<Exception>(() => Run(service, "rawset(math, 'floor', print)"));
			Assert.Equal(1.0, Run(service, "return math.floor(1.5)").Number());
		}

		[Fact]
		public void DefaultLibraryTableAndGlobalFunction_CannotBeReplaced()
		{
			using var service = CreateService();

			Assert.ThrowsAny<Exception>(() => Run(service, "math = {}"));
			Assert.ThrowsAny<Exception>(() => Run(service, "print = 1"));
			Assert.Equal(1.0, Run(service, "return math.floor(1.5)").Number());
			Assert.Equal("function", Run(service, "return type(print)").Str());
		}

		[Fact]
		public void DefaultLibrary_StaysReadable()
		{
			using var service = CreateService();

			Assert.Equal(1.0, Run(service, "return math.floor(1.5)").Number());
			Assert.Equal("a,b", Run(service, "return table.concat({'a', 'b'}, ',')").Str());
			Assert.Equal(4.0, Run(service, "return string.len('abcd')").Number());
			Assert.Equal("ABC", Run(service, "return ('abc'):upper()").Str());
		}

		[Fact]
		public void PairsAndIndex_SeeTheSameLibraryTable()
		{
			using var service = CreateService();

			Assert.Equal("true", Run(service,
				"for k, v in pairs(_G) do if k == 'math' then return tostring(v == math) end end return 'missing'").Str());
		}

		[Fact]
		public void LibraryExtension_LandsNextToTheSealedMembers()
		{
			using var service = CreateService(Script("ext", "math", "_NS.parse = function(text) return text end"));

			Assert.Equal("1+1", Run(service, "return math.parse('1+1')").Str());
			Assert.Equal(1.0, Run(service, "return math.floor(1.5)").Number());
		}

		[Fact]
		public void Reset_KeepsTheDefaultLibrariesSealed()
		{
			using var service = CreateService();

			service.Scripts.RefreshAllScripts();

			Assert.ThrowsAny<Exception>(() => Run(service, "string.format = print"));
			Assert.Equal("5", Run(service, "return string.format('%d', 5)").Str());
			Assert.Equal("ABC", Run(service, "return ('abc'):upper()").Str());
			Assert.Equal(1.0, Run(service, "return math.floor(1.5)").Number());
		}

		[Fact]
		public void ChildNamespaces_AreSeenByPairsAndLength()
		{
			using var service = CreateService(Script("deep", "a.b", "_NS.x = 7"));

			Assert.Equal(1.0, Run(service, "return #a").Number());
			Assert.Equal(7.0, Run(service,
				"for k, v in pairs(a) do if k == 'b' then return v.x end end return -1").Number());
		}

		[Fact]
		public void NamespaceName_BeatsAPublishedValue()
		{
			using var service = CreateService(
				Script("first", "git", "_NS.repo = 'value'"),
				Script("second", "git.repo", "_NS.x = 7"));

			Assert.Equal(7.0, Run(service, "return git.repo.x").Number());
		}

		[Fact]
		public void Pairs_WalksOrdinaryData()
		{
			using var service = CreateService();

			// The library's own pairs resolves `next` through the raw global table, which the seal keeps empty, so the
			// prelude has to replace it; data tables outside any namespace still iterate.
			Assert.Equal("a=1,b=2", Run(service,
				"local out = {} for k, v in pairs({ a = 1, b = 2 }) do out[#out + 1] = k .. '=' .. v end " +
				"table.sort(out) return table.concat(out, ',')").Str());
		}
	}
}
