using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	[LuaApi(chatScoped: true)]
	public class LuaApiTask : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "task";

		/// <inheritdoc/>
		public override string Description => "Cancellation control for Lua calls: create handles, run a function detached from the host token, bind one to a handle, and override the context of a call.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.task");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.task.description");

		/// <inheritdoc />
		public override string? Namespace => "task";

		/// <inheritdoc />
		public override string? Manuals => """
			--- task - extended task utilities

			Supplements the AsyncLua `task` library, which keeps its own scheduling functions:
			task.delay, task.run, task.pararun and task.create (see the `asynclua` manuals). This part
			adds cancellation - a handle you control from Lua - and the functions that decide WHICH
			token a piece of Lua code runs under, so a call can be detached from the script's own
			cancellation or bound to a handle of your own.

			Every script runs under a token owned by the host: Stop, a closed chat or a cancelled tool
			fires it. That token is what the functions here swap.

			FUNCTIONS:

			--- task.create_cancellation([...]) -> cancellation
			  Creates a cancellation handle: a token you control from Lua.

			  Parameters (any number, all optional):
				- "linked": string - the literal "linked" links the handle to the token of the call
				  that creates it, so the handle fires when the host cancels this script.
				- a `cancellation` handle - links to it, so this handle fires when the other one does.

			  With no arguments the handle is independent: only its own cancel()/cancel_after() fires it.

			  Returns: cancellation - the handle (see CANCELLATION HANDLE below).

			  Throws if an argument is neither the string "linked" nor a cancellation handle.

			--- async task.without_cancellation(func, [args...]) -> ...
			  Calls func under a token that is never cancelled: the host's Stop no longer reaches this
			  call, neither between instructions nor inside an await.

			  Parameters:
				- func: function - the function to call.
				- args...: any (optional) - its arguments, passed positionally.

			  Returns: a task holding whatever func returns - always await it. The API itself is
			  asynchronous, so how func is declared changes nothing: a missing await hands you a task
			  where a value was expected.

			  Use it for work that must finish once started: a tool call, an upload, a commit.

			--- async task.with_cancellation(func, cancellation, [args...]) -> ...
			  Calls func under the token of the given handle.

			  Parameters:
				- func: function - the function to call.
				- cancellation: cancellation - the handle whose token the call runs under.
				- args...: any (optional) - its arguments, passed positionally.

			  Returns: a task holding whatever func returns, like without_cancellation.

			  The token REPLACES the caller's one, it does not link: the host's Stop is invisible
			  inside this call. Pass task.create_cancellation("linked") when both must stay in force.

			--- async task.with_context(func, context, [args...]) -> ...
			  Calls func under a copy of the current context, with the parts the context table names
			  overridden. A key left out (or nil) keeps the caller's behaviour.

			  Parameters:
				- func: function - the function to call.
				- context: table - what to override:
					print: function(input) - the sink behind the global print() of this call. A plain
					  function; it runs in the caller's context, so a print inside it does not call
					  itself.
					warn: function(input) - the same for warn(). When only print is given, warn()
					  falls back to it, exactly as the host does.
					globals: table - this table becomes the environment of the call and its _G, so
					  every global the body reads resolves here. The environment is FULLY isolated:
					  builtins (print, table, pairs...), dass.* and every other API are absent unless
					  the table carries them, and assignments land in the table. Only Lua code is
					  affected - a native function that brought an environment of its own keeps it.
					cancellation: cancellation - the token the call runs under. 0 erases cancellation
					  for the call, which is a different request from nil: nil means "do not override"
					  and keeps the caller's token. Any other value throws.
				- args...: any (optional) - its arguments, passed positionally.

			  Returns: a task holding whatever func returns, like without_cancellation.

			  The overrides live for this call only: they are copied into a clone of the context, and
			  every call the body makes inherits them.

			CANCELLATION HANDLE ('cancellation'):

			  Properties (read-only):
				- cancellable: boolean - true while the handle has not fired
				- cancellation_requested: boolean - true once it fired

			  Methods:
				- c:cancel() -> boolean - fires it now; false when it had already fired or was closed
				- c:cancel_after(ms) - fires it after the given milliseconds
				- c:close() - fires it and releases it; later cancel calls return false

			  Handles are chat-scoped: the chat closes whatever a script left open when it ends.

			WHAT A FIRE DOES:

			  - The token is checked before every Lua instruction, so a cancel interrupts a tight
				compute loop as well as an await.
			  - A pending await is raced against the token, so a long call is abandoned mid-flight.
			  - It is a cancellation, NOT a Lua error: `try/catch` and `pcall` never see it - the script
				simply stops and the host reports the cancellation. So a cancel_after deadline is a
				guard, not a handleable timeout - time.with_timeout is the one that reports it as a value.

			NOTES:
			  - A handle does nothing on its own: only code that runs INSIDE a call made with its token
				checks it, so a handle nobody bound to a call is just a flag.
			  - without_cancellation hides the host token from that call only; the rest of the script
				stays cancellable, and a nested async call inherits the detached token of its caller.
			  - A call cannot be entered with a token that already fired: the body never starts, the
				script stops at the call site.
			  - A handle linked with "linked" can never be observed by the script it belongs to: the
				host fires the token and aborts that script at the same moment. Read the flag on a
				handle you cancel yourself, or on one handed to a different call.

			EXAMPLES:

			  -- A tool call that must finish once started: Stop no longer reaches it
			  local r = await task.without_cancellation(dass.tool.call, "fs-write_file",
				{ path = "report.md", content = report })
			  if not r.success then print(r.content) end

			  -- A call under a token of your own, with its own deadline; the script stops together
			  -- with the deadline, so it guards the work instead of reporting a failure
			  local session = task.create_cancellation("linked")
			  session:cancel_after(30000)
			  local rows = await task.with_cancellation(collect_rows, session)

			  -- Capture print() and declare the environment the body may assume
			  local lines = {}
			  task.with_context(render, {
				print = function(line) table.insert(lines, line) end,
				globals = { table = table, string = string, pairs = pairs }
			  })

			  -- A call that can no longer be stopped, spelled with the context table
			  task.with_context(job, { cancellation = 0 })
			""";

		private readonly List<LuaCancellation> _cancellations = [];
		private readonly Lock _cancellationsLock = new();

		protected override void Dispose(bool disposing)
		{
			lock (_cancellationsLock)
				foreach (var cancellation in _cancellations)
					cancellation.Dispose();
		}

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["create_cancellation"] = new LuaCallbackFunction(CreateCancellation);
			ns["without_cancellation"] = new LuaCallbackFunction(WithoutCancellation);
			ns["with_cancellation"] = new LuaCallbackFunction(WithCancellation);
			ns["with_context"] = new LuaCallbackFunction(WithContext);

			return null;
		}

		private LuaValue[] CreateCancellation(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "task.create_cancellation", "[cancellations]");

			List<CancellationToken> tokens = [];
			for (int i = 0; i < args.Count; i++)
			{
				var arg = args[i];
				if (arg.Type == LuaType.String && arg.AsStringUnsafe() == "linked")
					tokens.Add(ctx.CancellationToken);
				else if (arg.TryUnwrapUserData() is LuaCancellation linkedCancellation)
					tokens.Add(linkedCancellation.Cts.Token);
				else
					throw args.Error($"argument {i + 1} must be a 'linked' string or a 'cancellation' handle.");
			}

			// CreateLinkedTokenSource rejects an empty set, so an independent handle gets a plain source.
			var cancellation = new LuaCancellation(tokens.Count == 0
				? new CancellationTokenSource()
				: CancellationTokenSource.CreateLinkedTokenSource(tokens.ToArray()));
			_cancellations.Add(cancellation);
			return [LuaCancellation.Wrap(cancellation)];
		}

		private static Task<LuaValue[]> WithoutCancellation(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "task.without_cancellation", "func");
			var func = ReadFunction(args);

			var newCtx = ctx.WithoutCancellation();
			return func.InvokeAsync(newCtx, args.Values[1..]);
		}

		private static Task<LuaValue[]> WithCancellation(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "task.with_cancellation", "func", "cancellation");
			var func = ReadFunction(args);

			if (args[1].TryUnwrapUserData() is not LuaCancellation cancellation)
				throw args.Error("argument 2 (cancellation) must be a cancellation handle.");

			var newCtx = ctx.WithCancellation(cancellation.Cts.Token);
			return func.InvokeAsync(newCtx, args.Values[2..]);
		}

		private static Task<LuaValue[]> WithContext(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "task.with_context", "func", "context");
			var func = ReadFunction(args);
			var context = args.Require<LuaTable>(1);

			var newCtx = ctx.Clone();

			// The sinks run in the caller's context, so a print inside a sink does not call itself.
			var printValue = context.Get("print");
			if (printValue.Type == LuaType.Function)
			{
				var printSink = printValue.AsFunctionUnsafe();
				newCtx.Print = input => printSink.Invoke(ctx, new LuaValue(input));
			}

			var warnValue = context.Get("warn");
			if (warnValue.Type == LuaType.Function)
			{
				var warnSink = warnValue.AsFunctionUnsafe();
				newCtx.Warn = input => warnSink.Invoke(ctx, new LuaValue(input));
			}

			var globalsValue = context.Get("globals");
			if (globalsValue.Type == LuaType.Table)
			{
				var globals = globalsValue.AsTableUnsafe();
				// _G inside the isolated table points at itself, so `_G.x = 1` still works.
				globals.Set(LuaVariables.GlobalTable, globals);
				newCtx.Globals = globals;
			}

			var cancellation = context.Get("cancellation");
			if (cancellation.Type == LuaType.Number)
			{
				if (cancellation.AsNumberUnsafe() != 0)
					throw args.Error("'cancellation' must be a cancellation handle, or 0 to erase cancellation.");
				newCtx.CancellationToken = default;
			}
			else if (cancellation.TryUnwrapUserData() is LuaCancellation cancellationHandle)
			{
				newCtx.CancellationToken = cancellationHandle.Cts.Token;
			}
			else if (!cancellation.IsNil)
			{
				throw args.Error("'cancellation' must be a cancellation handle, or 0 to erase cancellation.");
			}

			return func.InvokeAsync(newCtx, args.Values[2..]);
		}

		private static LuaFunction ReadFunction(LuaApiArgs args)
		{
			if (args[0].Type != LuaType.Function)
				throw args.Error("argument 1 (func) must be a function.");

			return args[0].AsFunctionUnsafe();
		}
	}
}
