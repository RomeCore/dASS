using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;
using Serilog;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for structured logging via Serilog: <c>dass.log.*</c>.
	/// Supports all Serilog levels with template-based message formatting.
	/// </summary>
	[LuaApi(chatScoped: false)]
	public class LuaApiLog : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "dass-log";

		/// <inheritdoc/>
		public override string Description => "Writes to the application log at Serilog levels, with message templates holding named placeholders.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.dass-log");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.dass-log.description");

		/// <inheritdoc/>
		public override string? Namespace => "dass.log";

		/// <inheritdoc/>
		public override string? Manuals => """
			--- dass.log - structured logging API

			Logs messages at various levels with template-based formatting.
			Supports named placeholders like {Name}, {Count}, etc.

			FUNCTIONS:

			--- dass.log.verbose(template, ...)
			--- dass.log.debug(template, ...)
			--- dass.log.info(template, ...)
			--- dass.log.warning(template, ...)
			--- dass.log.error(template, ...)
			--- dass.log.fatal(template, ...)

			  Each function takes a message template string followed by
			  optional positional arguments to fill in placeholders.

			  Parameters:
			    - template: string - message template (e.g. "User {Name} logged in")
			    - ...: any (optional) - values for placeholders, in order

			  Returns: nil

			EXAMPLES:

			  dass.log.info("Hello {Name}, you are {Age} years old", "John", 30)
			  dass.log.warning("Disk space low: {FreeMB} MB remaining", 42)
			  dass.log.error("Failed to process file {Path}: {Error}", "/tmp/x.txt", "not found")
			  dass.log.debug("X = {X}, Y = {Y}", 10, 20)
			  dass.log.verbose("Entering function {Func}", "calculate")
			  dass.log.fatal("System halted: {Reason}", "kernel panic")
			""";

		private readonly ILogger _logger;

		public LuaApiLog(ILogger logger)
		{
			_logger = logger;
		}

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["verbose"] = new LuaCallbackFunction(LogVerbose);
			ns["debug"] = new LuaCallbackFunction(LogDebug);
			ns["info"] = new LuaCallbackFunction(LogInfo);
			ns["warning"] = new LuaCallbackFunction(LogWarning);
			ns["error"] = new LuaCallbackFunction(LogError);
			ns["fatal"] = new LuaCallbackFunction(LogFatal);
			return null;
		}

		private LuaValue[] LogVerbose(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			LogWithLevel(rawArgs, "dass.log.verbose", (t, p) => _logger.Verbose(t, p));
			return [LuaValue.Nil];
		}

		private LuaValue[] LogDebug(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			LogWithLevel(rawArgs, "dass.log.debug", (t, p) => _logger.Debug(t, p));
			return [LuaValue.Nil];
		}

		private LuaValue[] LogInfo(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			LogWithLevel(rawArgs, "dass.log.info", (t, p) => _logger.Information(t, p));
			return [LuaValue.Nil];
		}

		private LuaValue[] LogWarning(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			LogWithLevel(rawArgs, "dass.log.warning", (t, p) => _logger.Warning(t, p));
			return [LuaValue.Nil];
		}

		private LuaValue[] LogError(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			LogWithLevel(rawArgs, "dass.log.error", (t, p) => _logger.Error(t, p));
			return [LuaValue.Nil];
		}

		private LuaValue[] LogFatal(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			LogWithLevel(rawArgs, "dass.log.fatal", (t, p) => _logger.Fatal(t, p));
			return [LuaValue.Nil];
		}

		private static void LogWithLevel(LuaValue[] rawArgs, string call, System.Action<string, object[]> logAction)
		{
			var args = new LuaApiArgs(rawArgs, call, "template");
			var template = args.Require<string>(0);

			if (args.Count == 1)
			{
				logAction(template, []);
				return;
			}

			var propertyValues = new object[args.Count - 1];
			for (int i = 1; i < args.Count; i++)
			{
				propertyValues[i - 1] = LuaValueToObject(args[i]);
			}

			logAction(template, propertyValues);
		}

		private static object LuaValueToObject(LuaValue val)
		{
			return val.Type switch
			{
				LuaType.Nil => null!,
				LuaType.Boolean => val.AsBooleanUnsafe(),
				LuaType.Number => val.AsNumberUnsafe(),
				LuaType.String => val.AsStringUnsafe(),
				// Convert to simple dict/array for readability
				LuaType.Table => TableToDictionary(val.AsTableUnsafe()),
				_ => val.ToString() ?? "?",
			};
		}

		private static Dictionary<string, object?> TableToDictionary(LuaTable table)
		{
			var dict = new Dictionary<string, object?>();
			foreach (var kv in table.Entries)
				dict.Add(kv.Key.ToString() ?? "?", LuaValueToObject(kv.Value));
			return dict;
		}
	}
}
