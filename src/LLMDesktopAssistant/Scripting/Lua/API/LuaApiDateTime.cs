using System.Globalization;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for date and time operations: <c>datetime.*</c>.
	/// </summary>
	[LuaApi(chatScoped: false)]
	public class LuaApiDateTime : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "datetime";

		/// <inheritdoc/>
		public override string Description => "Date and time values as datetime tables: current time, parsing, formatting, adding intervals, offset conversion and Unix timestamps.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.datetime");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.datetime.description");

		/// <inheritdoc/>
		public override string? Namespace => "datetime";

		/// <inheritdoc/>
		public override string? Manuals => """
			--- datetime - date and time API

			All functions work with datetime tables:
			  { year (number), is_leap_year (bool), month (1..12), day (1..31), day_of_week (1..7, from monday to sunday), day_of_year (1..366),
			    hour, min, sec, ms, is_dst, utc_offset (minutes), timestamp (unix epoch seconds) }

			The offset is part of the value: the fields are the wall clock in that offset, and the
			timestamp is the same instant for both. datetime.now() is UTC, datetime.now_local() is
			local time; format, add and diff keep whichever one the table came with.

			FUNCTIONS:

			--- datetime.now()
			  Returns the current UTC time as a datetime table.
			  Returns: table

			--- datetime.now_local()
			  Returns the current local time as a datetime table.
			  Returns: table

			--- datetime.parse(str, [format])
			  Parses a date/time string into a datetime table.
			  Parameters:
			    - str: string - date/time string
			    - format: string (optional) - .NET date format string.
			      If omitted, ISO 8601 and common formats are auto-detected.
			  Returns: table or nil on failure

			--- datetime.format(dt, [format])
			  Formats a datetime table into a string, using the table's own utc_offset -
			  a table from now_local prints local time, one from now prints UTC.
			  Parameters:
			    - dt: table - datetime table
			    - format: string (optional) - .NET date format string.
			      Default: "o" (ISO 8601: "2026-05-25T02:54:00.0000000Z")
			  Returns: string

			--- datetime.diff(dt1, dt2)
			  Returns the difference between two datetime tables in seconds.
			  Parameters:
			    - dt1: table - first datetime
			    - dt2: table - second datetime
			  Returns: number - dt1 - dt2 in seconds

			--- datetime.add(dt, interval)
			  Adds a time interval to a datetime table.
			  Parameters:
			    - dt: table - datetime table
			    - interval: table - interval with fields:
			      - years: number (optional)
			      - months: number (optional)
			      - days: number (optional)
			      - hours: number (optional)
			      - minutes: number (optional)
			      - seconds: number (optional)
			      - ms: number (optional, milliseconds)
			  Returns: table - new datetime (original unchanged, same utc_offset)

			--- datetime.utc(dt)
			  Converts a datetime table to UTC.
			  Parameters:
			    - dt: table - datetime table
			  Returns: table
			
			--- datetime.loc(dt)
			  Converts a datetime table to local time.
			  Parameters:
			    - dt: table - datetime table
			  Returns: table
			
			--- datetime.offset(dt, offset)
			  Converts a datetime table to a new offset.
			  Parameters:
			    - dt: table - datetime table
			    - offset: number - new offset in minutes from UTC
			  Returns: table
			
			--- datetime.timestamp(dt)
			  Returns the Unix epoch seconds from a datetime table, with the
			  milliseconds as the fraction.
			  Parameters:
				- dt: table - datetime table
			  Returns: number

			--- datetime.from_timestamp(ts)
			  Creates a datetime table from Unix epoch seconds. A fractional part is
			  kept to the millisecond.
			  Parameters:
				- ts: number - Unix epoch seconds
			  Returns: table

			EXAMPLES:

			  local now = datetime.now()
			  print(now.year, now.month, now.day)

			  -- Format
			  print(datetime.format(now, "yyyy-MM-dd HH:mm:ss"))

			  -- Parse
			  local dt = datetime.parse("2026-05-25T03:00:00Z")

			  -- Difference
			  local d1 = datetime.now()
			  local d2 = datetime.add(d1, {hours = 1})
			  print(datetime.diff(d2, d1)) -- 3600

			  -- Add
			  local tomorrow = datetime.add(now, {days = 1})

			  -- Timestamp, with the milliseconds as the fraction
			  print(datetime.timestamp(now)) -- 1764012345.678
			""";

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["now"] = new LuaCallbackFunction(Now);
			ns["now_local"] = new LuaCallbackFunction(NowLocal);
			ns["parse"] = new LuaCallbackFunction(Parse);
			ns["format"] = new LuaCallbackFunction(Format);
			ns["diff"] = new LuaCallbackFunction(Diff);
			ns["add"] = new LuaCallbackFunction(Add);
			ns["utc"] = new LuaCallbackFunction(Utc);
			ns["loc"] = new LuaCallbackFunction(Local);
			ns["offset"] = new LuaCallbackFunction(Offset);
			ns["timestamp"] = new LuaCallbackFunction(Timestamp);
			ns["from_timestamp"] = new LuaCallbackFunction(FromTimestamp);
			return null;
		}

		private static LuaValue[] Now(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			return [DateTimeToTable(DateTime.UtcNow)];
		}

		private static LuaValue[] NowLocal(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			return [DateTimeToTable(DateTime.Now)];
		}

		private static LuaValue[] Parse(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "datetime.parse", "str", "[format]");
			var str = args.Require<string>(0);
			var format = args.Optional<string>(1);

			try
			{
				if (format is not null)
				{
					var dt = DateTimeOffset.ParseExact(str, format, CultureInfo.InvariantCulture);
					return [DateTimeToTable(dt)];
				}

				var parsed = DateTimeOffset.Parse(str, CultureInfo.InvariantCulture);
				return [DateTimeToTable(parsed)];
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"datetime.parse() error: {ex.Message}");
			}
		}

		private static LuaValue[] Format(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "datetime.format", "dt", "[format]");

			if (TableToDateTime(args[0]) is not DateTimeOffset dt)
				throw args.Error("argument 1 (dt) must be a datetime table.");

			// ISO 8601 default.
			var format = args.Optional(1, "o");

			try
			{
				// The offset is part of the value: a table from now_local must not print as UTC.
				return [new LuaValue(dt.ToString(format, CultureInfo.InvariantCulture))];
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"datetime.format() error: {ex.Message}");
			}
		}

		private static LuaValue[] Diff(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "datetime.diff", "dt1", "dt2");

			var dt1 = TableToDateTime(args[0]);
			var dt2 = TableToDateTime(args[1]);
			if (dt1 == null || dt2 == null)
				throw args.Error("both arguments must be datetime tables.");

			// Wall clocks differ per offset: subtract the instants, not the clock readings.
			return [new LuaValue((dt1.Value.UtcDateTime - dt2.Value.UtcDateTime).TotalSeconds)];
		}

		private static LuaValue[] Add(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "datetime.add", "dt", "interval");

			if (TableToDateTime(args[0]) is not DateTimeOffset dt)
				throw args.Error("argument 1 (dt) must be a datetime table.");

			if (args[1].Type != LuaType.Table)
				throw args.Error("argument 2 (interval) must be a table.");

			var it = args[1].AsTableUnsafe();
			var years = GetIntField(it, "years", 0);
			var months = GetIntField(it, "months", 0);
			var days = GetIntField(it, "days", 0);
			var hours = GetIntField(it, "hours", 0);
			var minutes = GetIntField(it, "minutes", 0);
			var seconds = GetIntField(it, "seconds", 0);
			var ms = GetIntField(it, "ms", 0);

			// DateTimeOffset arithmetic keeps the offset, so a local table stays local after the shift.
			var result = dt.AddYears(years).AddMonths(months)
				.AddDays(days).AddHours(hours).AddMinutes(minutes).AddSeconds(seconds).AddMilliseconds(ms);

			return [DateTimeToTable(result)];
		}

		private static LuaValue[] Utc(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "datetime.utc", "dt");

			if (TableToDateTime(args[0]) is not DateTimeOffset dt)
				throw args.Error("argument 1 (dt) must be a datetime table.");

			return [DateTimeToTable(dt.ToUniversalTime())];
		}

		private static LuaValue[] Local(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "datetime.loc", "dt");

			if (TableToDateTime(args[0]) is not DateTimeOffset dt)
				throw args.Error("argument 1 (dt) must be a datetime table.");

			return [DateTimeToTable(dt.ToLocalTime())];
		}

		private static LuaValue[] Offset(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "datetime.offset", "dt", "offset");

			if (TableToDateTime(args[0]) is not DateTimeOffset dt)
				throw args.Error("argument 1 (dt) must be a datetime table.");

			var offset = args.Require<double>(1);

			return [DateTimeToTable(dt.ToOffset(TimeSpan.FromMinutes(offset)))];
		}

		private static LuaValue[] Timestamp(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "datetime.timestamp", "dt");

			if (TableToDateTime(args[0]) is not DateTimeOffset dt)
				throw args.Error("argument 1 (dt) must be a datetime table.");

			return [new LuaValue(ToUnixSeconds(dt))];
		}

		private static LuaValue[] FromTimestamp(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "datetime.from_timestamp", "ts");

			return [DateTimeToTable(FromUnixSeconds(args.Require<double>(0)))];
		}

		// --- Helpers ---

		private static LuaTable DateTimeToTable(DateTimeOffset dt)
		{
			var t = new LuaTable();
			t["year"] = new LuaValue(dt.Year);
			t["is_leap_year"] = LuaValue.FromBoolean(DateTime.IsLeapYear(dt.Year));
			t["month"] = new LuaValue(dt.Month);
			t["day"] = new LuaValue(dt.Day);
			t["day_of_week"] = new LuaValue(dt.DayOfWeek switch
			{
				DayOfWeek.Monday => 1,
				DayOfWeek.Tuesday => 2,
				DayOfWeek.Wednesday => 3,
				DayOfWeek.Thursday => 4,
				DayOfWeek.Friday => 5,
				DayOfWeek.Saturday => 6,
				DayOfWeek.Sunday => 7,
				_ => 0
			});
			t["day_of_year"] = new LuaValue(dt.DayOfYear);
			t["hour"] = new LuaValue(dt.Hour);
			t["min"] = new LuaValue(dt.Minute);
			t["sec"] = new LuaValue(dt.Second);
			t["ms"] = new LuaValue(dt.Millisecond);
			t["is_dst"] = LuaValue.FromBoolean(dt.DateTime.IsDaylightSavingTime());
			t["utc_offset"] = new LuaValue((int)dt.Offset.TotalMinutes);
			t["timestamp"] = new LuaValue(ToUnixSeconds(dt));
			return t;
		}

		private static DateTimeOffset? TableToDateTime(LuaValue value)
		{
			if (value.Type != LuaType.Table)
				return null;

			var t = value.AsTableUnsafe();

			// A bare `{ timestamp = ... }` carries no wall clock, so it can only be read as UTC.
			var hasClockFields = t.Get("year").Type == LuaType.Number || t.Get("month").Type == LuaType.Number ||
				t.Get("day").Type == LuaType.Number;
			if (!hasClockFields && t.Get("timestamp").TryRead(out double stamp))
				return FromUnixSeconds(stamp);

			var year = GetIntField(t, "year", 1);
			var month = GetIntField(t, "month", 1);
			var day = GetIntField(t, "day", 1);
			var hour = GetIntField(t, "hour", 0);
			var min = GetIntField(t, "min", 0);
			var sec = GetIntField(t, "sec", 0);
			var ms = GetIntField(t, "ms", 0);

			int offsetMinutes = GetIntField(t, "utc_offset", 0);
			var offset = TimeSpan.FromMinutes(offsetMinutes);

			try
			{
				var dt = new DateTimeOffset(year, month, day, hour, min, sec, ms, offset);
				return dt;
			}
			catch
			{
				return null;
			}
		}

		/// <summary>
		/// Reads Unix epoch seconds with a millisecond fraction as an instant.
		/// </summary>
		private static DateTimeOffset FromUnixSeconds(double seconds)
			=> DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Round(seconds * 1000.0, MidpointRounding.AwayFromZero));

		/// <summary>
		/// Writes an instant as Unix epoch seconds with a millisecond fraction.
		/// </summary>
		private static double ToUnixSeconds(DateTimeOffset dt)
			=> dt.ToUnixTimeMilliseconds() / 1000.0;

		private static int GetIntField(LuaTable t, string key, int defaultValue)
			=> t.Get(key).TryRead(out double number) ? (int)number : defaultValue;
	}
}
