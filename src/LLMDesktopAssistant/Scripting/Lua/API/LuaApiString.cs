using System.Globalization;
using System.Text;
using AsyncLua;
using AsyncLua.Libraries;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API with extended string utilities: <c>string.*</c>.
	/// Supplements the built-in string library with commonly needed functions.
	/// </summary>
	[LuaApi(chatScoped: false)]
	public class LuaApiString : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "string";

		/// <inheritdoc/>
		public override string Description => "String helpers beyond the built-in library: splitting, trimming, prefix and suffix checks, slugs, wrapping, truncation, padding and line splitting.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.string");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.string.description");

		/// <inheritdoc />
		public override string? Namespace => "string";

		/// <inheritdoc />
		public override string? Manuals => """
			--- string - extended string utilities

			Supplements the built-in Lua string library.

			FUNCTIONS:

			--- string.split(str, [delimiter], [plain])
			  Splits a string around every match of a delimiter.
			  Parameters:
			    - str: string - string to split
			    - delimiter: string or pattern (optional, default "%s+") - a delimiter with '%' is a
			      Lua pattern, any other one is matched literally
			    - plain: boolean (optional) - true forces a literal match, false forces a pattern;
			      omitted, the '%' rule above decides, so pass false for "[A-Z]+" or "^,"
			  Returns: table - array of substrings; the default whitespace split drops empty
			    fields, an explicit delimiter keeps them

			--- string.trim(str)
			--- string.trim_left(str)
			--- string.trim_right(str)
			  Removes whitespace from both ends (or one side) of a string.

			--- string.startswith(str, prefix)
			--- string.endswith(str, suffix)
			  Checks if a string starts/ends with a given substring.
			  Returns: boolean

			--- string.contains(str, substr)
			  Checks if a string contains a substring.
			  Returns: boolean

			--- string.slug(str)
			  Converts a string to a URL-friendly slug.
			  Replaces spaces with hyphens, removes special chars,
			  converts to lowercase, handles basic transliteration.
			  Parameters:
			    - str: string - input text
			  Returns: string - e.g. "Hello World!" -> "hello-world"

			--- string.wrap(str, width, [indent])
			  Wraps text to a specified line width.
			  Parameters:
			    - str: string - text to wrap
			    - width: number - maximum line width (default: 80)
			    - indent: string (optional) - prefix for each line (e.g. "> ")
			  Returns: string - wrapped text

			--- string.truncate(str, max_len, [suffix])
			  Cuts a string to at most max_len characters, suffix included; the suffix is dropped when it does not fit.
			  Parameters:
			    - str: string - input text
			    - max_len: number - maximum length of the result, suffix included
			    - suffix: string (optional, default "...") - suffix to append
			  Returns: string

			--- string.pad_left(str, total_width, [char])
			--- string.pad_right(str, total_width, [char])
			  Pads a string to a given width with a character.
			  Parameters:
			    - str: string - input string
			    - total_width: number - target length
			    - char: string (optional, default " ") - padding character
			  Returns: string

			--- string.lines(str)
			  Splits a string into lines (handles \\n, \\r\\n, \\r).
			  Returns: table - array of strings

			--- string.upper_first(str)
			  Capitalizes the first character of a string.
			  Parameters:
			    - str: string - input text
			  Returns: string - e.g. "hello" -> "Hello"

			EXAMPLES:

			  local parts = string.split("a,b,c", ",")
			  print(string.trim("  hello  "))
			  if string.startswith("hello", "he") then end
			  print(string.slug("Hello World!")) -- "hello-world"
			  print(string.wrap("long text...", 40))
			  print(string.truncate("long text", 6)) -- "lon..."
			""";

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["split"] = new LuaCallbackFunction(Split);
			ns["trim"] = new LuaCallbackFunction(Trim);
			ns["trim_left"] = new LuaCallbackFunction(TrimLeft);
			ns["trim_right"] = new LuaCallbackFunction(TrimRight);
			ns["startswith"] = new LuaCallbackFunction(StartsWith);
			ns["endswith"] = new LuaCallbackFunction(EndsWith);
			ns["contains"] = new LuaCallbackFunction(Contains);
			ns["slug"] = new LuaCallbackFunction(Slug);
			ns["wrap"] = new LuaCallbackFunction(Wrap);
			ns["truncate"] = new LuaCallbackFunction(Truncate);
			ns["pad_left"] = new LuaCallbackFunction(PadLeft);
			ns["pad_right"] = new LuaCallbackFunction(PadRight);
			ns["lines"] = new LuaCallbackFunction(Lines);
			ns["upper_first"] = new LuaCallbackFunction(UpperFirst);
			return null;
		}

		private static LuaValue[] Split(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "string.split", "str", "[delimiter]", "[plain]");
			var str = args.Require<string>(0);

			var delimiterValue = args.Optional<string>(1);
			bool defaultDelimiter = delimiterValue is null;
			string delimiter = delimiterValue ?? "%s+";

			// A '%' makes the delimiter a pattern; without one every character is literal,
			// which is what "split by ','" means to a caller.
			bool plain = !delimiter.Contains('%');
			if (args.Optional<bool>(2) is { } plainValue)
				plain = plainValue;

			var result = new LuaTable();
			int index = 0;
			foreach (string part in SplitByPattern(str, delimiter, plain))
			{
				// The default whitespace split drops empty fields; an explicit delimiter keeps them.
				if (defaultDelimiter && part.Length == 0)
					continue;
				result[++index] = new LuaValue(part);
			}

			return [result];
		}

		private static LuaValue[] Trim(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "string.trim", "str");
			return [new LuaValue(args.Require<string>(0).Trim())];
		}

		private static LuaValue[] TrimLeft(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "string.trim_left", "str");
			return [new LuaValue(args.Require<string>(0).TrimStart())];
		}

		private static LuaValue[] TrimRight(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "string.trim_right", "str");
			return [new LuaValue(args.Require<string>(0).TrimEnd())];
		}

		private static LuaValue[] StartsWith(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "string.startswith", "str", "prefix");
			return [LuaValue.FromBoolean(args.Require<string>(0).StartsWith(args.Require<string>(1)))];
		}

		private static LuaValue[] EndsWith(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "string.endswith", "str", "suffix");
			var str = args.Require<string>(0);
			var suffix = args.Require<string>(1);
			return [LuaValue.FromBoolean(str.EndsWith(suffix))];
		}

		private static LuaValue[] Contains(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "string.contains", "str", "substr");
			var str = args.Require<string>(0);
			var substr = args.Require<string>(1);
			return [LuaValue.FromBoolean(str.Contains(substr))];
		}

		private static LuaValue[] Slug(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "string.slug", "str");
			var slug = args.Require<string>(0).ToLowerInvariant();
			slug = RemoveDiacritics(slug);
			var sb = new StringBuilder();
			foreach (char c in slug)
			{
				if (char.IsLetterOrDigit(c))
					sb.Append(c);
				else if (c == ' ' || c == '-' || c == '_' || c == '.' || c == '~')
					sb.Append('-');
			}
			var result = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), "-{2,}", "-");
			result = result.Trim('-');
			return [new LuaValue(result)];
		}

		private static LuaValue[] Wrap(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "string.wrap", "str", "[width]", "[indent]");
			var str = args.Require<string>(0);

			int width = 80;
			if (args.Optional<double>(1) is { } widthValue)
			{
				width = (int)widthValue;
				if (width < 1)
					throw args.Error("argument 2 (width) must be positive.");
			}

			var indent = args.Optional(2, string.Empty);

			var words = str.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			var result = new StringBuilder();
			int lineLen = indent.Length;

			foreach (var word in words)
			{
				if (lineLen + word.Length > width && lineLen > indent.Length)
				{
					result.AppendLine();
					result.Append(indent);
					lineLen = indent.Length;
				}
				else if (lineLen > indent.Length)
				{
					result.Append(' ');
					lineLen++;
				}

				result.Append(word);
				lineLen += word.Length;
			}

			return [new LuaValue(result.ToString())];
		}

		private static LuaValue[] Truncate(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "string.truncate", "str", "max_len", "[suffix]");
			var str = args.Require<string>(0);
			int maxLen = (int)args.Require<double>(1);
			var suffix = args.Optional(2, "...");

			if (str.Length <= maxLen)
				return [new LuaValue(str)];

			if (maxLen <= suffix.Length)
				return [new LuaValue(str.Substring(0, maxLen))];

			return [new LuaValue(str.Substring(0, maxLen - suffix.Length) + suffix)];
		}

		private static LuaValue[] PadLeft(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "string.pad_left", "str", "total_width", "[char]");
			var str = args.Require<string>(0);
			int width = (int)args.Require<double>(1);
			char padChar = ReadPadChar(args);

			return [new LuaValue(str.PadLeft(width, padChar))];
		}

		private static LuaValue[] PadRight(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "string.pad_right", "str", "total_width", "[char]");
			var str = args.Require<string>(0);
			int width = (int)args.Require<double>(1);
			char padChar = ReadPadChar(args);

			return [new LuaValue(str.PadRight(width, padChar))];
		}

		private static char ReadPadChar(LuaApiArgs args)
		{
			var padText = args.Optional<string>(2);
			if (padText is null)
				return ' ';

			if (padText.Length == 0)
				throw args.Error("argument 3 (char) must be a non-empty string.");

			return padText[0];
		}

		private static LuaValue[] Lines(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "string.lines", "str");
			var lines = args.Require<string>(0).Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
			var result = new LuaTable();
			for (int i = 0; i < lines.Length; i++)
				result[i + 1] = new LuaValue(lines[i]);
			return [result];
		}

		private static LuaValue[] UpperFirst(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "string.upper_first", "str");
			var str = args.Require<string>(0);

			if (string.IsNullOrEmpty(str))
				return [new LuaValue(str)];

			return [new LuaValue(char.ToUpperInvariant(str[0]) + str.Substring(1))];
		}

		// --- Helpers ---

		/// <summary>
		/// Splits <paramref name="source"/> around every non-empty match of a Lua pattern or of a literal delimiter.
		/// </summary>
		/// <remarks>
		/// An empty match splits nothing, so a pattern such as <c>x*</c> leaves the source whole instead of
		/// cutting it at every position.
		/// </remarks>
		private static IEnumerable<string> SplitByPattern(string source, string pattern, bool plain)
		{
			int position = 0;
			foreach (var (start, end) in LuaPatternMatcher.EnumerateMatches(source, pattern, 1, plain))
			{
				if (start == end)
					continue;
				yield return source.Substring(position, start - position);
				position = end;
			}
			yield return source[position..];
		}

		private static string RemoveDiacritics(string text)
		{
			var formD = text.Normalize(NormalizationForm.FormD);
			var sb = new StringBuilder();
			foreach (char c in formD)
			{
				var uc = CharUnicodeInfo.GetUnicodeCategory(c);
				if (uc != UnicodeCategory.NonSpacingMark)
					sb.Append(c);
			}
			return sb.ToString().Normalize(NormalizationForm.FormC);
		}
	}
}
