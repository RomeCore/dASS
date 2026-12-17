using System.Security.Cryptography;
using System.Text;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for cryptography: <c>crypto.*</c>.
	/// Provides hashing (MD5, SHA1, SHA256, SHA512), HMAC, Base64 and random hex.
	/// </summary>
	[LuaApi(chatScoped: false)]
	public class LuaApiCrypto : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "crypto";

		/// <inheritdoc/>
		public override string Description => "Hashing, HMAC, Base64 and random hex helpers for the Lua script.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.crypto");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.crypto.description");

		/// <inheritdoc/>
		public override string? Namespace => "crypto";

		/// <inheritdoc/>
		public override string? Manuals => """
			--- crypto - cryptography API

			Provides hashing, HMAC, Base64 encoding/decoding and random hex generation.

			All hash/HMAC functions accept either a string or a table of bytes as input.

			FUNCTIONS:

			--- crypto.md5(data)
			--- crypto.sha1(data)
			--- crypto.sha256(data)
			--- crypto.sha512(data)
			  Returns the hex-encoded hash of the input data.
			  Parameters:
			    - data: string or table of bytes - input data
			  Returns: string - lowercase hex digest

			--- crypto.hmac(key, data, algorithm)
			  Returns the hex-encoded HMAC of the input data.
			  Parameters:
			    - key: string or table of bytes - HMAC key
			    - data: string or table of bytes - input data
			    - algorithm: string - hash algorithm: "md5", "sha1", "sha256", "sha512"
			  Returns: string - lowercase hex digest

			--- crypto.base64_encode(data)
			  Encodes a string or bytes to Base64.
			  Parameters:
			    - data: string or table of bytes - data to encode
			  Returns: string - Base64 encoded

			--- crypto.base64_decode(str)
			  Decodes a Base64 string to plain text (UTF-8).
			  Parameters:
			    - str: string - Base64 encoded string
			  Returns: string - decoded text

			--- crypto.base64_decode_bytes(str)
			  Decodes a Base64 string to an array of bytes.
			  Parameters:
			    - str: string - Base64 encoded string
			  Returns: table - array of integers (0-255)

			--- crypto.random_hex(n)
			  Generates a random hex string of n bytes (2n hex chars).
			  Parameters:
			    - n: number - number of random bytes
			  Returns: string - hex string

			EXAMPLES:

			  -- Hash
			  print(crypto.md5("hello"))
			  print(crypto.sha256("hello"))

			  -- HMAC
			  print(crypto.hmac("key", "message", "sha256"))

			  -- Base64
			  print(crypto.base64_encode("hello world"))
			  local decoded = crypto.base64_decode("aGVsbG8gd29ybGQ=")

			  -- Random hex
			  local token = crypto.random_hex(16) -- 32 chars
			""";

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["md5"] = new LuaCallbackFunction(Md5);
			ns["sha1"] = new LuaCallbackFunction(Sha1);
			ns["sha256"] = new LuaCallbackFunction(Sha256);
			ns["sha512"] = new LuaCallbackFunction(Sha512);
			ns["hmac"] = new LuaCallbackFunction(Hmac);
			ns["base64_encode"] = new LuaCallbackFunction(Base64Encode);
			ns["base64_decode"] = new LuaCallbackFunction(Base64Decode);
			ns["base64_decode_bytes"] = new LuaCallbackFunction(Base64DecodeBytes);
			ns["random_hex"] = new LuaCallbackFunction(RandomHex);
			return null;
		}

		private static LuaValue[] Md5(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "crypto.md5", "data");
			return [new LuaValue(HexEncode(MD5.HashData(GetBytes(args, 0))))];
		}

		private static LuaValue[] Sha1(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "crypto.sha1", "data");
			return [new LuaValue(HexEncode(SHA1.HashData(GetBytes(args, 0))))];
		}

		private static LuaValue[] Sha256(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "crypto.sha256", "data");
			return [new LuaValue(HexEncode(SHA256.HashData(GetBytes(args, 0))))];
		}

		private static LuaValue[] Sha512(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "crypto.sha512", "data");
			return [new LuaValue(HexEncode(SHA512.HashData(GetBytes(args, 0))))];
		}

		private static LuaValue[] Hmac(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "crypto.hmac", "key", "data", "algorithm");

			var key = GetBytes(args, 0);
			var data = GetBytes(args, 1);
			var algorithm = args.Require<string>(2);

			byte[] hash;
			switch (algorithm.ToLowerInvariant())
			{
				case "md5":
					hash = HMACMD5.HashData(key, data);
					break;
				case "sha1":
					hash = HMACSHA1.HashData(key, data);
					break;
				case "sha256":
					hash = HMACSHA256.HashData(key, data);
					break;
				case "sha512":
					hash = HMACSHA512.HashData(key, data);
					break;
				default:
					throw args.Error($"unknown algorithm '{algorithm}'. Supported: md5, sha1, sha256, sha512.");
			}

			return [new LuaValue(HexEncode(hash))];
		}

		private static LuaValue[] Base64Encode(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "crypto.base64_encode", "data");
			return [new LuaValue(Convert.ToBase64String(GetBytes(args, 0)))];
		}

		private static LuaValue[] Base64Decode(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "crypto.base64_decode", "str");
			var bytes = Convert.FromBase64String(args.Require<string>(0));
			return [new LuaValue(Encoding.UTF8.GetString(bytes))];
		}

		private static LuaValue[] Base64DecodeBytes(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "crypto.base64_decode_bytes", "str");
			var bytes = Convert.FromBase64String(args.Require<string>(0));
			var result = new LuaTable();
			for (int i = 0; i < bytes.Length; i++)
				result[i + 1] = new LuaValue(bytes[i]);
			return [result];
		}

		private static LuaValue[] RandomHex(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "crypto.random_hex", "n");
			var bytes = RandomNumberGenerator.GetBytes(args.Require<int>(0));
			return [new LuaValue(HexEncode(bytes))];
		}

		private static byte[] GetBytes(LuaApiArgs args, int index)
		{
			var value = args[index];
			if (value.Type == LuaType.String)
				return Encoding.UTF8.GetBytes(value.AsStringUnsafe());
			if (value.Type == LuaType.Table)
			{
				var table = value.AsTableUnsafe();
				var bytes = new byte[table.Length];
				for (int i = 0; i < table.Length; i++)
				{
					if (table.Get(i + 1).TryRead(out double num))
						bytes[i] = (byte)num;
				}
				return bytes;
			}
			throw args.Error($"argument {index + 1} must be a string or a table of bytes.");
		}

		private static string HexEncode(byte[] bytes)
		{
			return Convert.ToHexStringLower(bytes);
		}
	}
}
