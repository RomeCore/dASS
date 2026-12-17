using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Scripting.Lua.API;
using LLMDesktopAssistant.Utils;
using Serilog.Events;

namespace LLMDesktopAssistant.Scripting.Lua.Logs
{
	/// <summary>
	/// The filter shared by <c>dass.log.query</c> and <c>dass.log.subscribe</c>.
	/// </summary>
	/// <remarks>
	/// Every field narrows the set: an entry must be at or above <c>min_level</c>, be listed in <c>levels</c>
	/// when one is given, contain <c>text</c> and be newer than <c>since</c>. <c>last</c> is not a predicate but
	/// the size of the tail window the caller keeps, applied after everything else matched.
	/// </remarks>
	public class LuaLogFilter
	{
		/// <summary>
		/// Initialises a filter.
		/// </summary>
		/// <param name="minLevel">The lowest level that passes.</param>
		/// <param name="levels">The accepted levels, or <see langword="null"/> when any level passes.</param>
		/// <param name="text">The case-insensitive substring the rendered message or the template must contain, or <see langword="null"/>.</param>
		/// <param name="since">The last sequence the caller has already seen.</param>
		/// <param name="last">How many newest matching entries to return, or <see cref="int.MaxValue"/> for all of them.</param>
		public LuaLogFilter(LogEventLevel minLevel, ImmutableHashSet<LogEventLevel>? levels, string? text,
			long since, int last)
		{
			MinLevel = minLevel;
			Levels = levels;
			Text = text;
			Since = since;
			Last = last;
		}

		/// <summary>
		/// The lowest level that passes.
		/// </summary>
		public LogEventLevel MinLevel { get; }

		/// <summary>
		/// The accepted levels, or <see langword="null"/> when any level passes.
		/// </summary>
		public ImmutableHashSet<LogEventLevel>? Levels { get; }

		/// <summary>
		/// The case-insensitive substring the rendered message or the template must contain,
		/// or <see langword="null"/>.
		/// </summary>
		public string? Text { get; }

		/// <summary>
		/// The last sequence the caller has already seen.
		/// </summary>
		public long Since { get; }

		/// <summary>
		/// How many newest matching entries to return, or <see cref="int.MaxValue"/> for all of them.
		/// </summary>
		public int Last { get; }

		/// <summary>
		/// Parses a filter table, or returns the pass-everything filter for a missing one.
		/// </summary>
		/// <param name="value">The filter table or <c>nil</c>.</param>
		/// <param name="call">The Lua call the filter came from, used in error messages.</param>
		/// <exception cref="LuaRuntimeException">The value is not a table or a field has the wrong shape.</exception>
		public static LuaLogFilter Parse(LuaValue value, string call)
		{
			if (value.IsNil)
				return new LuaLogFilter(LogEventLevel.Verbose, null, null, 0, int.MaxValue);

			if (value.Type != LuaType.Table)
				throw new LuaRuntimeException($"{call}: the filter must be a table or nil.");

			var options = new LuaApiOptions(call, value.AsTableUnsafe(), "filter");

			var minLevel = LogEventLevel.Verbose;
			if (options.Optional<string>("min_level") is { } minLevelString &&
				!LuaLogLevels.TryParse(minLevelString, out minLevel))
			{
				throw options.Error($"min_level must be one of: {LuaLogLevels.Names}, got '{minLevelString}'.");
			}

			ImmutableHashSet<LogEventLevel>? levels = null;
			if (options.Optional<LuaTable>("levels") is { } levelsTable)
			{
				var builder = ImmutableHashSet.CreateBuilder<LogEventLevel>();
				foreach (var entry in levelsTable.Entries)
				{
					if (!entry.Value.TryRead(out string levelName))
						throw options.Error("levels must contain only level names.");

					if (!LuaLogLevels.TryParse(levelName, out var level))
						throw options.Error($"levels has an unknown level '{levelName}'. Known: {LuaLogLevels.Names}.");

					builder.Add(level);
				}

				levels = builder.ToImmutable();
			}

			var text = options.Optional<string>("text");

			var since = (long)(options.Optional("since", 0.0));

			var last = int.MaxValue;
			if (options.Optional<double>("last") is { } lastNumber)
				last = lastNumber <= 0 ? 0 : (int)Math.Min(int.MaxValue, lastNumber);

			return new LuaLogFilter(minLevel, levels, text, since, last);
		}

		/// <summary>
		/// Checks whether one buffered event passes this filter.
		/// </summary>
		public bool Matches(RenderedLogEvent entry)
		{
			if (entry.Sequence <= Since)
				return false;

			if (entry.Level < MinLevel)
				return false;

			if (Levels is not null && !Levels.Contains(entry.Level))
				return false;

			if (Text is not null
				&& !entry.Rendered.Contains(Text, StringComparison.OrdinalIgnoreCase)
				&& !entry.Template.Contains(Text, StringComparison.OrdinalIgnoreCase))
				return false;

			return true;
		}
	}
}
