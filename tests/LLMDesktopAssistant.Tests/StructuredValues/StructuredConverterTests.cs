using System.Text.Json.Nodes;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.StructuredValues;
using LLMDesktopAssistant.StructuredValues.Converters;

namespace LLMDesktopAssistant.Tests.StructuredValues
{
	/// <summary>
	/// The conversions the Lua APIs rely on: numbers of any backing type survive a JSON round trip, and
	/// a Lua table that carries something unrepresentable can be converted with the unsupported entries
	/// dropped instead of failing the whole call.
	/// </summary>
	public class StructuredConverterTests
	{
		[Fact]
		public void ToConstNodeValue_KeepsNumbersCreatedFromInts()
		{
			var node = new JsonObject
			{
				["total"] = 19,
				["rolls"] = new JsonArray(1, 2, 3)
			};

			var dictionary = Assert.IsAssignableFrom<INodeDictionaryValue>(node.ToConstNodeValue());

			Assert.Equal(19d, Assert.IsAssignableFrom<INodeNumberValue>(dictionary.Items["total"]).Value);
			Assert.Equal(3, Assert.IsAssignableFrom<INodeArrayValue>(dictionary.Items["rolls"]).Items.Count);
		}

		[Fact]
		public void ToLuaValue_KeepsNumbersOfTheJsonTree()
		{
			var node = new JsonObject { ["total"] = 19 };
			var table = node.ToConstNodeValue().ToLuaValue().Table();

			Assert.Equal(19d, table["total"].Number());
		}

		[Fact]
		public void ToConstNodeValue_ThrowsOnUnsupportedLuaValues()
		{
			var table = new LuaTable();
			table["name"] = new LuaValue("broken");
			table["callback"] = new LuaCallbackFunction((ctx, args) => []);

			Assert.Throws<ArgumentException>(() => new LuaValue(table).ToConstNodeValue());
		}

		[Fact]
		public void ToConstNodeValue_TolerantDropsUnsupportedLuaValues()
		{
			var table = new LuaTable();
			table["name"] = new LuaValue("kept");
			table["callback"] = new LuaCallbackFunction((ctx, args) => []);

			var dictionary = Assert.IsAssignableFrom<INodeDictionaryValue>(new LuaValue(table).ToConstNodeValue(tolerant: true));

			Assert.True(dictionary.Items.ContainsKey("name"));
			Assert.False(dictionary.Items.ContainsKey("callback"));
		}
	}
}
