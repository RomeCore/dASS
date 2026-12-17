using System.Collections.Immutable;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Desktop.Scripting.ExternalProcess;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Scripting;
using LLMDesktopAssistant.Scripting.Lua;
using LLMDesktopAssistant.Scripting.Lua.API;
using LLMDesktopAssistant.StructuredValues;
using LLMDesktopAssistant.StructuredValues.Converters;

namespace LLMDesktopAssistant.Desktop.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for the out-of-process script languages: <c>script.&lt;language&gt;.*</c>.
	/// </summary>
	/// <remarks>
	/// One namespace holds one subtable per language this platform can run. The body is written to a temporary file and
	/// executed inside the chat's addon environment, so a python snippet sees the same venv an addon does.
	/// </remarks>
	[LuaApi(chatScoped: true)]
	public class LuaApiScript(
		ExternalProcessEngineRegistry registry,
		IChatSettingsService chatSettings,
		IServiceProvider services) : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "script";

		/// <inheritdoc/>
		public override string Description => "Runs code in out-of-process script languages such as Python, PowerShell, bash and batch, returning the JSON they print.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.script");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.script.description");
		
		/// <inheritdoc/>
		public override string? Namespace => namespaceName;

		/// <inheritdoc/>
		public override string? Manuals => """
			--- script - out-of-process script languages

			Each language this machine can run is a subtable of `script`: $SCRIPT_ENGINES$.
			A language that is not listed there cannot run.

			The body runs from a temporary file inside the chat's addon environment (the python
			venv included) and with the chat's working directory.

			FUNCTIONS (each language):

			--- async script.<lang>.exec(code, [variables], [pattern], [options]) -> table, error
			  Runs the code and returns the JSON it printed.

			  Parameters:
			    - code: string - the script body.
			    - variables: table (optional) - globals assigned before the body, by name.
			      Python and PowerShell receive native values (dict/list/number); bash and batch
			      receive JSON text. Names must be identifiers and may not collide with the names
			      the language's own preamble uses (os, sys, PATH, ...).
			    - pattern: string (optional) - for example "@@*@@". The JSON is then taken between
			      the first and the last marker, so the body may print other lines. Without a
			      pattern the whole standard output must be the JSON.
			    - options: table (optional) - only { timeout_seconds = N } (default 300).

			  Returns: table - the parsed JSON, or nil plus the reason. A non-zero exit code, an
			  unparsable promise or a timeout is that second value, not an exception. Cancellation
			  (Stop, closed chat) and a malformed argument are exceptions.

			--- script.<lang>.run_terminal(code, [variables]) -> terminal, error
			  Runs the code in an interactive terminal and returns a handle WITHOUT waiting.
			  Attach it with msg:append_data(term). The handle is the one process.run_terminal
			  returns: pid, is_running, exit_code, text(), write(), write_line(), kill(), and
			  `await term:wait()` for the exit code. There is no JSON channel and no timeout here.

			--- script.<lang>.available() -> boolean
			  Whether the interpreter was found. Cached after the first call.

			--- script.<lang>.version() -> string or nil
			  What the interpreter prints for its version, or nil when it is unavailable.

			A prompt context runs on every prompt build, so a process started there is a process
			per request.

			EXAMPLES:

			  local err, r = await script.python.exec([[
			  import json
			  print(json.dumps({"sum": sum(xs), "n": len(xs)}))
			  ]], { xs = {1, 2, 3} })
			  if err then print("failed:", err) else print(r.sum, r.n) end

			  -- the body may print around the payload
			  local e, r2 = await script.python.exec([[
			  import json
			  print("debug")
			  print("@@", json.dumps({"ok": True}), "@@")
			  ]], nil, "@@*@@")

			  -- an interactive session
			  local term, terr = script.powershell.run_terminal("Write-Host 'hello'; Read-Host")
			  if term then msg:append_data(term) else print(terr) end
			""".Replace("$SCRIPT_ENGINES$", string.Join(", ", registry.LanguageNames.Select(name => $"{namespaceName}.{name}")));

		private const string namespaceName = "script";
		private const int defaultTimeoutSeconds = 300;
		private const int maximumErrorLength = 4000;
		private const string timeoutOption = "timeout_seconds";

		/// <inheritdoc/>
		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			foreach (var name in registry.LanguageNames)
			{
				if (registry.ResolveLanguage(name) is not { } language)
					continue;

				var table = luaService.ResolveNamespaceTable($"{namespaceName}.{name}");
				table["exec"] = new LuaCallbackFunction(
					(ctx, args) => ExecAsync(language.Engine, name, ctx, args));
				table["run_terminal"] = new LuaCallbackFunction(
					(ctx, args) => RunTerminal(language.Engine, name, ctx, args));
				// isAsync: false - an auto-await: the caller writes available(), not await available().
				table["available"] = new LuaCallbackFunction(
					(ctx, _) => AvailableAsync(language.Engine, ctx), isAsync: false);
				table["version"] = new LuaCallbackFunction(
					(ctx, _) => VersionAsync(language.Engine, ctx), isAsync: false);

				// The manual lives on `script`; the subtable carries the same text so manuals(script.python) works.
				luaService.AddNamespaceManual(luaService.TryGetNamespace($"{namespaceName}.{name}")!, name, Manuals);
			}

			return null;
		}

		private async Task<LuaValue[]> ExecAsync(IExternalProcessScriptEngine engine, string language,
			LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var function = $"{namespaceName}.{language}.exec";
			var args = new LuaApiArgs(rawArgs, function, "code", "[variables]", "[pattern]", "[options]");
			var code = ReadCode(args);
			var variables = ReadVariables(args[1]);
			var (outputMode, pattern) = ReadPattern(args[2]);
			var timeout = ReadTimeout(args, 3);

			ExternalProcessScriptResult result;
			try
			{
				result = await engine.RunAsync(new ExternalProcessScriptParameters
				{
					Kind = ScriptableAddonKind.None,
					Body = code,
					Variables = variables,
					InputMode = ScriptInputMode.Auto,
					OutputMode = outputMode,
					OutputPattern = pattern,
					ProcessName = $"{namespaceName}.{language}",
					TimeOut = TimeSpan.FromSeconds(timeout)
				}, services, ctx.CancellationToken);
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex)
			{
				// A rejected variable name is the author's mistake, so it is an exception like any bad argument.
				throw new LuaRuntimeException(ex.Message);
			}

			if (result.Status is ExternalProcessStatus.Cancelled)
				throw new OperationCanceledException(ctx.CancellationToken);

			if (result.Status is not ExternalProcessStatus.Succeeded)
				return [LuaValue.Nil, DescribeFailure(result)];

			return [result.Json.ToConstNodeValue().ToLuaValue()];
		}

		private LuaValue[] RunTerminal(IExternalProcessScriptEngine engine, string language,
			LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var function = $"{namespaceName}.{language}.run_terminal";
			var args = new LuaApiArgs(rawArgs, function, "code", "[variables]");
			var code = ReadCode(args);
			var variables = ReadVariables(args[1]);

			ExternalProcessScriptStartResult start;
			try
			{
				start = engine.StartInTerminal(new ExternalProcessScriptTerminalParameters
				{
					Kind = ScriptableAddonKind.None,
					Body = code,
					Variables = variables,
					InputMode = ScriptInputMode.Auto,
					ProcessName = $"{namespaceName}.{language}",
					Wait = false
				}, services, ctx.CancellationToken);
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException(ex.Message);
			}

			if (!start.Started)
				return [LuaValue.Nil, new LuaValue(start.Error ?? "The script did not start.")];

			return [LuaTerminal.Wrap(new LuaTerminal(start.Process!))];
		}

		private async Task<LuaValue[]> AvailableAsync(IExternalProcessScriptEngine engine, LuaCallingContext ctx)
		{
			var check = await CheckAsync(engine, ctx);
			return [LuaValue.FromBoolean(check.Available)];
		}

		private async Task<LuaValue[]> VersionAsync(IExternalProcessScriptEngine engine, LuaCallingContext ctx)
		{
			var check = await CheckAsync(engine, ctx);
			return [check.Version is null ? LuaValue.Nil : new LuaValue(check.Version)];
		}

		private Task<ScriptEngineAvailability> CheckAsync(IExternalProcessScriptEngine engine, LuaCallingContext ctx)
			=> engine.CheckAvailabilityAsync(chatSettings.Settings.Environment,
				cancellationToken: ctx.CancellationToken);

		private static string ReadCode(LuaApiArgs args)
		{
			return args.Require<string>(0);
		}

		private static ImmutableDictionary<string, INodeValue?> ReadVariables(LuaValue value)
		{
			if (value.IsNil)
				return ImmutableDictionary<string, INodeValue?>.Empty;

			if (value.Type != LuaType.Table)
				throw new LuaRuntimeException("Variables must be a table of name -> value.");

			var variables = ImmutableDictionary.CreateBuilder<string, INodeValue?>();
			foreach (var entry in value.AsTableUnsafe().Entries)
			{
				if (!entry.Key.TryRead(out string name))
					throw new LuaRuntimeException("Variable names must be strings.");

				variables[name] = entry.Value.ToConstNodeValue(tolerant: true);
			}

			return variables.ToImmutable();
		}

		private static (ScriptOutputMode Mode, string? Pattern) ReadPattern(LuaValue value)
		{
			if (value.IsNil)
				return (ScriptOutputMode.Whole, null);

			if (value.Type != LuaType.String)
				throw new LuaRuntimeException("The output pattern must be a string like \"@@*@@\".");

			return (ScriptOutputMode.Pattern, value.AsStringUnsafe());
		}

		private static int ReadTimeout(LuaApiArgs args, int index)
		{
			if (args[index].IsNil)
				return defaultTimeoutSeconds;

			if (args[index].Type != LuaType.Table)
				throw args.Error($"argument {index + 1} (options) must be a table.");

			var options = new LuaApiOptions(args.Call, args[index].AsTableUnsafe(), "options");
			var timeout = defaultTimeoutSeconds;
			foreach (var entry in options.Table.Entries)
			{
				if (!entry.Key.TryRead(out string key) || key != timeoutOption)
					throw options.Error($"Unknown option '{entry.Key}'.");

				if (!entry.Value.TryRead(out double seconds))
					throw options.Error($"Option '{timeoutOption}' must be a number.");

				timeout = Math.Max(1, (int)seconds);
			}

			return timeout;
		}

		private static LuaValue DescribeFailure(ExternalProcessScriptResult result)
		{
			// The exit code and stderr are what a Lua author can act on; the engine's own message names the internal
			// command line, which is noise (and a path leak) from here.
			if (result.Status is ExternalProcessStatus.ProcessFailed && result.ExitCode is { } exitCode)
			{
				var stderr = Tail(result.Stderr);
				return new LuaValue(stderr.Length > 0
					? $"exit code {exitCode}: {stderr}"
					: $"exit code {exitCode} with no output on standard error.");
			}

			var message = Tail(result.Error);
			return new LuaValue(message.Length > 0 ? message : "The script failed.");
		}

		private static string Tail(string? text)
		{
			var value = text?.Trim() ?? string.Empty;
			return value.Length <= maximumErrorLength ? value : value[^maximumErrorLength..];
		}
	}
}
