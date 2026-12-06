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

		private static LuaTuple Now(LuaCallingContext ctx, LuaValue[] args)
		{
			return new LuaTuple(DateTimeToTable(DateTime.UtcNow));
		}

		private static LuaTuple NowLocal(LuaCallingContext ctx, LuaValue[] args)
		{
			return new LuaTuple(DateTimeToTable(DateTime.Now));
		}

		private static LuaTuple Parse(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("datetime.parse(str, [format]): at least 1 argument expected.");

			if (!args[0].TryToString(out var str))
				throw new LuaRuntimeException("datetime.parse(): first argument must be a string.");

			try
			{
				if (args.Length > 1 && args[1] is not LuaNil)
				{
					if (!args[1].TryToString(out var format))
						throw new LuaRuntimeException("datetime.parse(): second argument must be a string (format).");
					var dt = DateTimeOffset.ParseExact(str, format, CultureInfo.InvariantCulture);
					return new LuaTuple(DateTimeToTable(dt));
				}

				var parsed = DateTimeOffset.Parse(str, CultureInfo.InvariantCulture);
				return new LuaTuple(DateTimeToTable(parsed));
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"datetime.parse() error: {ex.Message}");
			}
		}

		private static LuaTuple Format(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("datetime.format(dt, [format]): at least 1 argument expected.");

			var dt = TableToDateTime(args[0] as LuaTable);
			if (dt == null)
				throw new LuaRuntimeException("datetime.format(): first argument must be a datetime table.");

			var format = "o"; // ISO 8601 default
			if (args.Length > 1 && args[1] is not LuaNil)
			{
				if (!args[1].TryToString(out var fmt))
					throw new LuaRuntimeException("datetime.format(): second argument must be a string (format).");
				format = fmt;
			}

			try
			{
				// The offset is part of the value: a table from now_local must not print as UTC.
				return new LuaTuple(new LuaString(dt.Value.ToString(format, CultureInfo.InvariantCulture)));
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"datetime.format() error: {ex.Message}");
			}
		}

		private static LuaTuple Diff(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 2)
				throw new LuaRuntimeException("datetime.diff(dt1, dt2): at least 2 arguments expected.");

			var dt1 = TableToDateTime(args[0] as LuaTable);
			var dt2 = TableToDateTime(args[1] as LuaTable);
			if (dt1 == null || dt2 == null)
				throw new LuaRuntimeException("datetime.diff(): both arguments must be datetime tables.");

			// Wall clocks differ per offset: subtract the instants, not the clock readings.
			return new LuaTuple(new LuaNumber((dt1.Value.UtcDateTime - dt2.Value.UtcDateTime).TotalSeconds));
		}

		private static LuaTuple Add(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 2)
				throw new LuaRuntimeException("datetime.add(dt, interval): at least 2 arguments expected.");

			if (args[0] is not LuaTable t || TableToDateTime(t) is not DateTimeOffset dt)
				throw new LuaRuntimeException("datetime.add(): first argument must be a datetime table.");

			var interval = args[1];
			if (interval is not LuaTable it)
				throw new LuaRuntimeException("datetime.add(): second argument must be a table (interval).");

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

			return new LuaTuple(DateTimeToTable(result));
		}

		private static LuaTuple Utc(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("datetime.utc(dt): at least 1 argument expected.");

			if (TableToDateTime(args[0] as LuaTable) is not DateTimeOffset dt)
				throw new LuaRuntimeException("datetime.utc(): first argument must be a datetime table.");

			return new LuaTuple(DateTimeToTable(dt.ToUniversalTime()));
		}

		private static LuaTuple Local(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("datetime.loc(dt): at least 1 argument expected.");

			if (TableToDateTime(args[0] as LuaTable) is not DateTimeOffset dt)
				throw new LuaRuntimeException("datetime.loc(): first argument must be a datetime table.");

			return new LuaTuple(DateTimeToTable(dt.ToLocalTime()));
		}

		private static LuaTuple Offset(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 2)
				throw new LuaRuntimeException("datetime.offset(dt, offset): at least 2 arguments expected.");

			if (TableToDateTime(args[0] as LuaTable) is not DateTimeOffset dt)
				throw new LuaRuntimeException("datetime.offset(): first argument must be a datetime table.");

			if (!args[1].TryToNumber(out var offset))
				throw new LuaRuntimeException("datetime.offset(): second argument must be a number (offset in minutes).");

			return new LuaTuple(DateTimeToTable(dt.ToOffset(TimeSpan.FromMinutes(offset))));
		}

		private static LuaTuple Timestamp(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("datetime.timestamp(dt): at least 1 argument expected.");

			if (TableToDateTime(args[0] as LuaTable) is not DateTimeOffset dt)
				throw new LuaRuntimeException("datetime.timestamp(): first argument must be a datetime table.");

			return new LuaTuple(new LuaNumber(ToUnixSeconds(dt)));
		}

		private static LuaTuple FromTimestamp(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("datetime.from_timestamp(ts): at least 1 argument expected.");

			if (!args[0].TryToNumber(out var ts))
				throw new LuaRuntimeException("datetime.from_timestamp(): first argument must be a number.");

			return new LuaTuple(DateTimeToTable(FromUnixSeconds(ts)));
		}

		// --- Helpers ---

		private static LuaTable DateTimeToTable(DateTimeOffset dt)
		{
			var t = new LuaTable();
			t["year"] = new LuaNumber(dt.Year);
			t["is_leap_year"] = LuaBoolean.FromBoolean(DateTime.IsLeapYear(dt.Year));
			t["month"] = new LuaNumber(dt.Month);
			t["day"] = new LuaNumber(dt.Day);
			t["day_of_week"] = new LuaNumber(dt.DayOfWeek switch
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
			t["day_of_year"] = new LuaNumber(dt.DayOfYear);
			t["hour"] = new LuaNumber(dt.Hour);
			t["min"] = new LuaNumber(dt.Minute);
			t["sec"] = new LuaNumber(dt.Second);
			t["ms"] = new LuaNumber(dt.Millisecond);
			t["is_dst"] = LuaBoolean.FromBoolean(dt.DateTime.IsDaylightSavingTime());
			t["utc_offset"] = new LuaNumber((int)dt.Offset.TotalMinutes);
			t["timestamp"] = new LuaNumber(ToUnixSeconds(dt));
			return t;
		}

		private static DateTimeOffset? TableToDateTime(LuaTable? t)
		{
			if (t is null)
				return null;

			// A bare `{ timestamp = ... }` carries no wall clock, so it can only be read as UTC.
			var hasClockFields = t.Get("year") is LuaNumber || t.Get("month") is LuaNumber || t.Get("day") is LuaNumber;
			if (!hasClockFields && t.Get("timestamp") is LuaNumber stamp)
				return FromUnixSeconds(stamp.Value);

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
		{
			var val = t.Get(key);
			if (val is LuaNumber number)
				return (int)number.Value;
			return defaultValue;
		}
	}
}
