using System.Text.RegularExpressions;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for regular expressions: <c>regex.*</c>.
	/// </summary>
	[LuaApi(chatScoped: false)]
	public class LuaApiRegex : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "regex";

		/// <inheritdoc/>
		public override string Description => "Regular expression operations using .NET syntax: test, match, match all, replace, split and escape, with an optional flags string.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.regex");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.regex.description");

		/// <inheritdoc/>
		public override string? Namespace => "regex";

		/// <inheritdoc/>
		public override string? Manuals => """
			--- regex - regular expressions API

			Provides classic regular expression operations using .NET regex syntax.
			All functions accept an optional 'flags' string parameter.

			Available flags (combine as needed, e.g. "im"):
			  i - ignore case
			  m - multiline (^ and $ match line boundaries)
			  s - singleline (. matches newline)
			  x - ignore pattern whitespace
			  b - disable backtracking
			  o - sets the one-second timeout
			  f - (replace only) replace only the first occurrence

			FUNCTIONS:

			--- regex.test(pattern, text, [flags])
			  Returns true if the pattern matches anywhere in the text.
			  Parameters:
			    - pattern: string - Regular expression
			    - text: string - Text to search
			    - flags: string (optional) - Regex flags
			  Returns: boolean

			--- regex.match(pattern, text, [flags])
			  Returns the first match with detailed info.
			  Parameters:
			    - pattern: string - Regular expression
			    - text: string - Text to search
			    - flags: string (optional) - Regex flags
			  Returns: table or nil
			  Result fields:
			    - value: string - The matched text
			    - start: number - Start position (1-based)
			    - stop: number - End position (1-based, inclusive)
			    - length: number - Match length
			    - groups: table - Group captures. Numeric keys (1..n) and named keys.
			      Each group: { value (string or nil), start, end, length }
				- group_names: array of strings - Named group names

			--- regex.matches(pattern, text, [flags])
			  Returns all non-overlapping matches.
			  Parameters:
			    - pattern: string - Regular expression
			    - text: string - Text to search
			    - flags: string (optional) - Regex flags
			  Returns: array of match tables (same as regex.match result)
			Iterate as: for _, m in ipairs(regex.matches(...)) do print(m.value) end

			--- regex.replace(pattern, replacement, text, [flags])
			  Replaces matches with replacement string.
			  Parameters:
			    - pattern: string - Regular expression
			    - replacement: string - Replacement (supports $1, ${name}, $&, $`, $', $_)
			    - text: string - Input text
			    - flags: string (optional) - Regex flags, plus "f" for count=1
			  Returns: string

			--- regex.split(pattern, text, [flags])
			  Splits text by the regex pattern.
			  Parameters:
			    - pattern: string - Regular expression delimiter
			    - text: string - Text to split
			    - flags: string (optional) - Regex flags
			  Returns: array of strings

			--- regex.escape(text)
			  Escapes all regex metacharacters in the text.
			  Parameters:
			    - text: string - Text to escape
			  Returns: string

			EXAMPLES:

			  -- Test
			  if regex.test("hello", "Hello World", "i") then
			    print("Found!")
			  end

			  -- Match with groups
			  local m = regex.match("(\\w+)@(\\w+)", "user@example.com")
			  print(m.groups[1].value) -- "user"

			  -- Position info
			  local m2 = regex.match("\\d+", "abc123def")
			  print(m2.value, m2.start, m2.stop, m2.length) -- 123  4  6  3

			  -- All matches
			  for _, w in ipairs(regex.matches("\\w+", "Hello World")) do
			    print(w.value)
			  end

			  -- Replace
			  print(regex.replace("\\d+", "[#]", "abc123def456")) -- "abc[#]def[#]"

			  -- Split
			  local parts = regex.split("[,\\s]+", "a, b, c")
			  print(parts[1]) -- "a"

			  -- Escape
			  print(regex.escape("(hello)")) -- "\\(hello\\)"
			""";

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["test"] = new LuaCallbackFunction(Test);
			ns["match"] = new LuaCallbackFunction(Match);
			ns["matches"] = new LuaCallbackFunction(Matches);
			ns["replace"] = new LuaCallbackFunction(Replace);
			ns["split"] = new LuaCallbackFunction(Split);
			ns["escape"] = new LuaCallbackFunction(Escape);
			return null;
		}

		private static LuaValue[] Test(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "regex.test", "pattern", "text", "[flags]");
			var pattern = args.Require<string>(0);
			var text = args.Require<string>(1);

			var (flags, timeout, _) = ParseFlags(args, 2);
			try
			{
				var regex = new Regex(pattern, flags, timeout);
				return [LuaValue.FromBoolean(regex.IsMatch(text))];
			}
			catch (ArgumentException ex)
			{
				throw new LuaRuntimeException($"Regex error: {ex.Message}");
			}
		}

		private static LuaValue[] Match(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "regex.match", "pattern", "text", "[flags]");
			var pattern = args.Require<string>(0);
			var text = args.Require<string>(1);

			var (flags, timeout, _) = ParseFlags(args, 2);
			try
			{
				var regex = new Regex(pattern, flags, timeout);
				var match = regex.Match(text);
				if (!match.Success)
					return [LuaValue.Nil];

				return [MatchToTable(regex, match)];
			}
			catch (ArgumentException ex)
			{
				throw new LuaRuntimeException($"Regex error: {ex.Message}");
			}
		}

		private static LuaValue[] Matches(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "regex.matches", "pattern", "text", "[flags]");
			var pattern = args.Require<string>(0);
			var text = args.Require<string>(1);

			var (flags, timeout, _) = ParseFlags(args, 2);
			try
			{
				var regex = new Regex(pattern, flags, timeout);
				var matches = regex.Matches(text);

				var resultArray = new LuaTable();
				for (int i = 0; i < matches.Count; i++)
				{
					resultArray[i + 1] = MatchToTable(regex, matches[i]);
				}
				return [resultArray];
			}
			catch (ArgumentException ex)
			{
				throw new LuaRuntimeException($"Regex error: {ex.Message}");
			}
		}

		private static LuaValue[] Replace(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "regex.replace", "pattern", "replacement", "text", "[flags]");
			var pattern = args.Require<string>(0);
			var replacement = args.Require<string>(1);
			var text = args.Require<string>(2);

			var (regexOptions, timeout, countOne) = ParseFlags(args, 3);

			try
			{
				var regex = new Regex(pattern, regexOptions, timeout);

				string result;
				if (countOne)
					result = regex.Replace(text, replacement, 1);
				else
					result = regex.Replace(text, replacement);

				return [new LuaValue(result)];
			}
			catch (ArgumentException ex)
			{
				throw new LuaRuntimeException($"Regex error: {ex.Message}");
			}
		}

		private static LuaValue[] Split(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "regex.split", "pattern", "text", "[flags]");
			var pattern = args.Require<string>(0);
			var text = args.Require<string>(1);

			var (flags, timeout, _) = ParseFlags(args, 2);
			try
			{
				var regex = new Regex(pattern, flags, timeout);
				var parts = regex.Split(text);

				var resultArray = new LuaTable();
				for (int i = 0; i < parts.Length; i++)
				{
					resultArray[i + 1] = new LuaValue(parts[i]);
				}
				return [resultArray];
			}
			catch (ArgumentException ex)
			{
				throw new LuaRuntimeException($"Regex error: {ex.Message}");
			}
		}

		private static LuaValue[] Escape(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "regex.escape", "text");
			var text = args.Require<string>(0);

			try
			{
				return [new LuaValue(Regex.Escape(text))];
			}
			catch (ArgumentException ex)
			{
				throw new LuaRuntimeException($"Regex error: {ex.Message}");
			}
		}

		private static (RegexOptions Options, TimeSpan Timeout, bool CountOne) ParseFlags(LuaApiArgs args, int flagsIndex)
		{
			var options = RegexOptions.None;
			var timeout = Regex.InfiniteMatchTimeout;
			bool countOne = false;

			if (args.Optional<string>(flagsIndex) is { } flags)
			{
				foreach (char c in flags)
				{
					switch (c)
					{
						case 'i': options |= RegexOptions.IgnoreCase; break;
						case 'm': options |= RegexOptions.Multiline; break;
						case 's': options |= RegexOptions.Singleline; break;
						case 'x': options |= RegexOptions.IgnorePatternWhitespace; break;
						case 'b': options |= RegexOptions.NonBacktracking; break;
						case 'o': timeout = TimeSpan.FromSeconds(1); break;
						case 'f': countOne = true; break;
						default:
							throw args.Error($"unknown regex flag '{c}'. Supported: i, m, s, x, b, o, f.");
					}
				}
			}

			return (options, timeout, countOne);
		}

		private static LuaTable MatchToTable(Regex regex, Match match)
		{
			var t = new LuaTable();

			t["value"] = new LuaValue(match.Value);
			t["start"] = new LuaValue(match.Index + 1);
			t["stop"] = new LuaValue(match.Index + match.Length);
			t["length"] = new LuaValue(match.Length);

			// Group names list
			var groupNamesTable = new LuaTable();
			var groupNames = regex.GetGroupNames();
			int nameIdx = 1;
			foreach (var name in groupNames)
			{
				if (!int.TryParse(name, out _))
				{
					groupNamesTable[nameIdx] = new LuaValue(name);
					nameIdx++;
				}
			}
			t["group_names"] = nameIdx == 1 ? new LuaTable() : groupNamesTable;

			// Groups
			var groupsTable = new LuaTable();
			foreach (var name in groupNames)
			{
				var group = match.Groups[name];
				var groupTable = new LuaTable();

				if (group.Success)
				{
					groupTable["value"] = new LuaValue(group.Value);
					groupTable["start"] = new LuaValue(group.Index + 1);
					groupTable["end"] = new LuaValue(group.Index + group.Length);
					groupTable["length"] = new LuaValue(group.Length);
				}
				else
				{
					groupTable["value"] = LuaValue.Nil;
					groupTable["start"] = LuaValue.Nil;
					groupTable["stop"] = LuaValue.Nil;
					groupTable["length"] = new LuaValue(0);
				}

				if (int.TryParse(name, out int numericKey))
					groupsTable[numericKey] = groupTable;
				else
					groupsTable[name] = groupTable;
			}
			t["groups"] = groupsTable;

			return t;
		}
	}
}
