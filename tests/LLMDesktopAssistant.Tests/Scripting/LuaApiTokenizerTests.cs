using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Scripting.Lua.API;

namespace LLMDesktopAssistant.Tests.Scripting;

/// <summary>
/// Drives <c>tokenizer.heuristic_count</c> through a real Lua state: the namespace table, the callback and
/// the number it returns only exist once Lua touches them.
/// </summary>
public class LuaApiTokenizerTests
{
	[Fact]
	public async Task HeuristicCount_ReturnsTheEstimate()
	{
		var lua = CreateRuntime();

		var result = await lua.ExecuteAsync("""return tokenizer.heuristic_count("Hello, world!")""");

		Assert.Equal(3, Assert.IsType<LuaNumber>(result[0]).Value);
	}

	[Fact]
	public async Task HeuristicCount_CountsCyrillic()
	{
		var lua = CreateRuntime();

		var result = await lua.ExecuteAsync("""return tokenizer.heuristic_count("Привет, мир!")""");

		Assert.Equal(4, Assert.IsType<LuaNumber>(result[0]).Value);
	}

	[Fact]
	public async Task HeuristicCount_ReturnsZeroForEmptyText()
	{
		var lua = CreateRuntime();

		var result = await lua.ExecuteAsync("""return tokenizer.heuristic_count("")""");

		Assert.Equal(0, Assert.IsType<LuaNumber>(result[0]).Value);
	}

	[Fact]
	public async Task HeuristicCount_RejectsANonString()
	{
		var lua = CreateRuntime();

		var result = await lua.ExecuteAsync("""
			local ok, err = pcall(tokenizer.heuristic_count, 42)
			return ok, tostring(err)
			""");

		Assert.False(Assert.IsType<LuaBoolean>(result[0]).Value);
		Assert.Contains("must be a string", Assert.IsType<LuaString>(result[1]).Value, StringComparison.Ordinal);
	}

	private static LuaState CreateRuntime()
	{
		var lua = new LuaState().LoadDefaultLibraries();
		var api = new LuaApiTokenizer();
		var ns = new LuaTable();

		lua.Globals.Set("tokenizer", ns);
		api.Populate(lua.Globals, ns, null!);

		return lua;
	}
}
