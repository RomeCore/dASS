using System.Text;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.StructuredValues.Converters;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for BSON encoding/decoding: <c>bson.*</c>.
	/// Supports both the byte-table form the rest of the Lua API uses for binary data and the text forms
	/// (Base64 by default, hex on request).
	/// </summary>
	[LuaApi(chatScoped: false)]
	public class LuaApiBson : LuaApiBase
	{
		private const string formatBase64 = "base64";
		private const string formatHex = "hex";
		private const string formatBytes = "bytes";

		/// <inheritdoc/>
		public override string Name => "bson";

		/// <inheritdoc/>
		public override string Description => "BSON encoding and decoding of documents as Base64, hex or raw byte tables.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.bson");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.bson.description");

		/// <inheritdoc/>
		public override string? Namespace => "bson";

		/// <inheritdoc/>
		public override string? Manuals => """
		--- bson - BSON encoding and decoding API

		BSON is the binary document format used by MongoDB and LiteDB. Unlike JSON, it is a binary
		format, so the output is returned as Base64 text or as a table of bytes.

		FUNCTIONS:

		--- bson.encode(value, [format])
		  Serializes a Lua table into a BSON document.
		  Parameters:
		    - value: table - the document to serialize; the root must be a table with string keys
		    - format: string - "base64" (default), "hex" or "bytes"
		  Returns: string for "base64"/"hex", a table of integers (0-255) for "bytes"
		  The root is always a document: BSON has no way to mark a top-level value as an array.
		  Values that cannot be represented (userdata, threads) are dropped; functions are carried
		  as marker strings and revived on decode.

		--- bson.decode(data, [format])
		  Parses a BSON document into a Lua value.
		  Parameters:
		    - data: string or table - Base64/hex text, or a table of bytes (the table form
		      works for any format value)
		    - format: string - how the string is encoded: "base64" (default) or "hex"
		  Returns: table
		  Throws on malformed BSON and on unsupported element types.

		NOTES:
		  - Numbers are written as BSON doubles; int32 and int64 elements read back as numbers.
		  - BSON types the structured model cannot carry (ObjectId, Decimal128, binary, dates,
		    regular expressions) are rejected on decode.

		EXAMPLES:

		  -- Encode to Base64
		  local s = bson.encode({name = "John", age = 30})
		  print(s)

		  -- Encode to raw bytes and write them to a file
		  local bytes = bson.encode({kind = "blob", size = 3}, "bytes")
		  fs.write_binary("doc.bson", bytes)

		  -- Decode back
		  local doc = bson.decode(s)
		  print(doc.name) -- "John"

		  -- Round trip through a file
		  local doc = bson.decode(fs.read_binary("doc.bson"))
		  print(doc.kind) -- "blob"
		""";

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["encode"] = new LuaCallbackFunction(Encode);
			ns["decode"] = new LuaCallbackFunction(Decode);
			return null;
		}

		private static LuaValue[] Encode(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			try
			{
				var args = new LuaApiArgs(rawArgs, "bson.encode", "value", "[format]");
				var format = GetFormat(args);
				var value = args[0].ToConstNodeValue(tolerant: true);
				if (value is null)
					throw args.Error($"argument 1 (value) of type '{args[0].TypeName}' cannot be encoded.");

				return [FormatBytes(value.ToBsonBytes(), format)];
			}
			catch (LuaRuntimeException)
			{
				throw;
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"BSON encode error: {ex.Message}");
			}
		}

		private static LuaValue[] Decode(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			try
			{
				var args = new LuaApiArgs(rawArgs, "bson.decode", "data", "[format]");
				var format = GetFormat(args);
				var node = ReadBytes(args, format).ToConstNodeValue();
				return [node.ToLuaValue()];
			}
			catch (LuaRuntimeException)
			{
				throw;
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"BSON decode error: {ex.Message}");
			}
		}

		private static string GetFormat(LuaApiArgs args)
		{
			var requested = args.Optional<string>(1);
			if (requested is null)
				return formatBase64;

			var format = requested.ToLowerInvariant();
			return format is formatBase64 or formatHex or formatBytes
				? format
				: throw args.Error($"unknown format '{requested}'. Supported: {formatBase64}, {formatHex}, {formatBytes}.");
		}

		private static LuaValue FormatBytes(byte[] bytes, string format) => format switch
		{
			formatHex => new LuaValue(Convert.ToHexStringLower(bytes)),
			formatBytes => ToByteTable(bytes),
			_ => new LuaValue(Convert.ToBase64String(bytes)),
		};

		private static LuaTable ToByteTable(byte[] bytes)
		{
			var table = LuaExtensions.CreateArrayTable();
			for (int i = 0; i < bytes.Length; i++)
				table[i + 1] = new LuaValue(bytes[i]);
			return table;
		}

		private static byte[] ReadBytes(LuaApiArgs args, string format)
		{
			var value = args[0];
			if (value.Type == LuaType.Table)
				return FromByteTable(value.AsTableUnsafe(), args);

			if (value.Type != LuaType.String)
				throw args.Error("argument 1 (data) must be a string or a table of bytes.");

			if (format == formatBytes)
				throw args.Error("raw bytes must be passed as a table of integers, not as a string.");

			var text = value.AsStringUnsafe();
			return format == formatHex
				? Convert.FromHexString(text)
				: Convert.FromBase64String(text);
		}

		private static byte[] FromByteTable(LuaTable table, LuaApiArgs args)
		{
			var bytes = new byte[table.Length];
			for (int i = 0; i < bytes.Length; i++)
			{
				if (!table.Get(i + 1).TryRead(out double number) ||
					number < byte.MinValue ||
					number > byte.MaxValue ||
					number != Math.Truncate(number))
				{
					throw args.Error($"item {i + 1} of the byte table must be an integer 0-255.");
				}

				bytes[i] = (byte)number;
			}

			return bytes;
		}
	}
}
