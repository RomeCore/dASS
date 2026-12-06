using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.StructuredValues.Converters;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for JSON encoding/decoding: <c>json.*</c>.
	/// Registered in the global namespace as "json".
	/// Uses System.Text.Json.Nodes for both encoding and decoding.
	/// </summary>
	[LuaApi(chatScoped: false)]
	public class LuaApiJson : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "json";

		/// <inheritdoc/>
		public override string Description => "JSON parsing and serialization of Lua values, with a tolerant decoder for malformed input.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.json");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.json.description");

		/// <inheritdoc/>
		public override string? Namespace => "json";

		/// <inheritdoc/>
		public override string? Manuals => """
		--- json - JSON encoding and decoding API

		Provides JSON serialization and deserialization functions.
		Handles nil, tables, arrays, strings, numbers and booleans.

		FUNCTIONS:

		--- json.decode(str)
		  Parses a strict JSON string into a Lua value.
		  Parameters:
		    - str: string - JSON string to parse
		  Returns: Lua value (table, string, number, boolean, nil)
		  Throws on invalid JSON.

		--- json.decode_tolerant(str)
		  Parses a lenient JSON string using a tolerant parser that handles:
		    - Single-quoted strings ('...')
		    - Missing quotes around keys/values
		    - Trailing commas in arrays/objects
		    - Unclosed brackets
		    - JavaScript comments (// and /* )
		    - NaN, Infinity, +infinity, -infinity
		    - Wrong escape sequences
		    - Unquoted string values
		  Parameters:
		    - str: string - lenient JSON string to parse
		  Returns: Lua value (table, string, number, boolean, nil)
		  Returns nil on parse failure instead of throwing.

		--- json.encode(value, [indented])
		  Serializes a Lua value into a JSON string.
		  Parameters:
		    - value: any - Lua value to serialize (table, string, number, boolean, nil)
		    - indented: boolean - If true, the output will be formatted for readability
		  Returns: string

		NOTES:
		  - Use json.decode_tolerant() for parsing LLM output that often
		    contains uncompleted or malformed JSON (missing quotes, trailing commas, etc.)
		  - Lua tables with sequential integer keys (1..n) are encoded as JSON arrays.
		  - Lua tables with string/non-sequential keys are encoded as JSON objects.
		  - Mixed tables (array part + object part) are encoded as objects,
		    with numeric keys converted to strings.
		  - Empty tables are encoded as JSON objects by default, but tables
		    previously decoded from arrays or created using table.empty_array() will be encoded as arrays.
		  - Values that cannot be encoded (functions, userdata, threads) are dropped: an object key disappears,
		    and an array element disappears with the later elements shifting down.

		EXAMPLES:

		  -- Decode (strict)
		  local t = json.decode('{"name":"John","age":30}')
		  print(t.name) -- "John"
		  print(t.age)  -- 30

		  -- Decode (tolerant) - handles malformed JSON from LLMs
		  local t = json.decode_tolerant("{ name: 'John', age: 30, }")
		  print(t.name) -- "John"

		  -- Encode
		  local s = json.encode({hello = "world", num = 42})
		  print(s) -- '{"hello":"world","num":42}'

		  -- Encode array
		  local s = json.encode({"a", "b", "c"})
		  print(s) -- '["a","b","c"]'
		""";

		private static readonly JsonSerializerOptions _serializationOptions = new()
		{
			Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
		};

		private static readonly JsonSerializerOptions _indentedSerializationOptions = new()
		{
			Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
			WriteIndented = true
		};

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["decode"] = new LuaCallbackFunction(Decode);
			ns["decode_tolerant"] = new LuaCallbackFunction(DecodeTolerant);
			ns["encode"] = new LuaCallbackFunction(Encode);
			return null;
		}

		private static LuaTuple Decode(LuaCallingContext ctx, LuaValue[] args)
		{
			try
			{
				if (args.Length < 1)
					throw new LuaRuntimeException("json.decode(str): at least 1 argument expected.");

				if (args[0] is not LuaString jsonStr)
					throw new LuaRuntimeException($"json.decode(str): expected a string, got {args[0].TypeName}.");

				var node = JsonNode.Parse(jsonStr.Value);
				return new LuaTuple(node.ToConstNodeValue().ToLuaValue());
			}
			catch (LuaRuntimeException)
			{
				throw;
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"JSON decode error: {ex.Message}");
			}
		}

		private static LuaTuple DecodeTolerant(LuaCallingContext ctx, LuaValue[] args)
		{
			try
			{
				if (args.Length < 1)
					throw new LuaRuntimeException("json.decode_tolerant(str): at least 1 argument expected.");

				if (args[0] is not LuaString jsonStr)
					throw new LuaRuntimeException($"json.decode_tolerant(str): expected a string, got {args[0].TypeName}.");

				var node = TolerantJsonParser.Parse(jsonStr.Value);
				return new LuaTuple(node.ToConstNodeValue().ToLuaValue());
			}
			catch (LuaRuntimeException)
			{
				throw;
			}
			catch (Exception)
			{
				return new LuaTuple(LuaNil.Instance);
			}
		}

		private static LuaTuple Encode(LuaCallingContext ctx, LuaValue[] args)
		{
			try
			{
				if (args.Length < 1)
					throw new LuaRuntimeException("json.encode(value, [indented]): at least 1 argument expected.");

				bool indented = false;
				if (args.Length > 1 && args[1] is LuaBoolean bVal && bVal.Value)
					indented = true;

				var value = args[0];
				var node = value.ToConstNodeValue(tolerant: true).ToJsonNode();
				var options = indented ? _indentedSerializationOptions : _serializationOptions;
				string s = node?.ToJsonString(options) ?? "null";
				return new LuaTuple(new LuaString(s));
			}
			catch (LuaRuntimeException)
			{
				throw;
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"JSON encode error: {ex.Message}");
			}
		}
	}
}
