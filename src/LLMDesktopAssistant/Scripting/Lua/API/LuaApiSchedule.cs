using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Scripting.Lua.Scheduling;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for the chat scheduler: <c>dass.schedule.*</c>.
	/// </summary>
	/// <remarks>
	/// The scheduler is chat-scoped on purpose: a job belongs to the chat, so a pinned chat that boots the
	/// script on application start is the one way to get a job that is always armed.
	/// </remarks>
	[LuaApi(chatScoped: true)]
	public class LuaApiSchedule(ChatScheduler scheduler) : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "dass-schedule";

		/// <inheritdoc/>
		public override string Description => "Schedules chat-scoped Lua callbacks by millisecond period, cron expression or single Unix timestamp through dass.schedule.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.dass-schedule");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.dass-schedule.description");

		/// <inheritdoc />
		public override string? Namespace => "dass.schedule";

		/// <inheritdoc />
		public override string? Manuals => """
			--- dass.schedule - chat scheduler

			Runs a function later, on a grid or on the calendar. A job belongs to the chat: it survives the tool
			call, the turn and Stop, and dies when the chat closes, when dass.schedule.clear() runs, or when its
			handle is cancelled. Reloading addons rebuilds the Lua state and drops every job too.

			CALLBACK ARGUMENTS:

			  fn(missed, last_shot)
			    missed    - how many firings were skipped. Its meaning depends on the trigger:
			                every: always a number. How many grid steps were skipped (from in the past, or a
			                       firing that outlived its period). 0 in the normal case.
			                cron:  nil when catch_slot is not set, -1 on the first firing of a slot,
			                       0 on a normal firing, n>0 when n occurrences passed between the stored
			                       slot stamp and the registration - that firing happens immediately.
			                at:    nil, a one-shot has nothing to skip.
			    last_shot - Unix timestamp of the previous firing, or nil. Delivered even without a slot.
			                Convert it with datetime.from_timestamp(last_shot) when details are needed.

			FUNCTIONS:

			--- dass.schedule.every(fn, options) -> schedule
			  Repeats on a millisecond grid.
			  options (required):
			    - period: number - period in milliseconds, at least 50 (required)
			    - delay: number - milliseconds to wait from `from` before the first firing (default 0)
			    - from: number - Unix timestamp the count starts at (default: now)
			    - grid: boolean (default true) - true: firings land on from + delay + period * n and a firing
			      that runs too long skips grid steps, which the next firing sees in `missed`; false: the next
			      firing is `period` after the previous one finishes and `missed` is always 0.
			  A `from` in the past is not an error: the grid is kept and the skipped steps are counted.

			--- dass.schedule.cron(fn, options) -> schedule
			  Follows a calendar rule in local time.
			  options (required):
			    - expression: string (required) - UNIX cron cron expression with five fields: minute hour day-of-month month day-of-week.
			      Supports * , - / and the names JAN..DEC and MON..SUN; 0 and 7 both mean Sunday.
			    - catch_slot: string (optional) - the slot that remembers the last firing across restarts.

			  Without catch_slot the job waits silently for the next occurrence. With it, the registration
			  itself may fire: -1 when the slot has no stamp yet, or the number of occurrences that passed
			  since the stamp. The stamp is rewritten on every firing.

			--- dass.schedule.at(fn, timestamp) -> schedule
			  Fires once at a Unix timestamp. A timestamp in the past is an error.

			--- dass.schedule.list() -> table
			  Every job of the chat as a schedule handle, disabled ones included.

			--- dass.schedule.clear() -> number
			  Cancels every job of the chat and returns how many were cancelled.

			--- dass.schedule.on_failure(fn) -> callback_registration
			  Subscribes one function to the failures of EVERY job of the chat.
			  fn(handle, error, count) - handle is the job that failed, error is the exception message,
			  count is how many failures in a row it has now.
			  Cancel the subscription with registration:cancel().

			--- dass.schedule.on_failure_disable(fn) -> callback_registration
			  Subscribes one function to the auto-disable of EVERY job of the chat.
			  fn(handle, error) - fires right after the third failure in a row disabled the job.

			SCHEDULE HANDLE:

			  Properties:
			    - id: number - unique inside the chat
			    - kind: string - "every", "cron" or "at"
			    - spec: string - the rule as text
			    - enabled: boolean - read and write; false stops the job but keeps it listed
			    - running: boolean - a firing is executing right now
			    - next_run: number|nil - Unix timestamp of the next firing
			    - run_count: number - firings attempted, failures included
			    - fail_count: number - failures in a row; a success resets it
			    - skipped: number - cron only: occurrences dropped because the previous firing was still running
			    - last_run: number|nil - Unix timestamp of the last firing
			    - last_error: string|nil - message of the last failure

			  Methods:
				- h:cancel() -> boolean - removes the job from the chat
				- h:on_failure(fn) -> callback_registration - same subscription, but only for this job;
				  fn(handle, error, count)
				- h:on_failure_disable(fn) -> callback_registration - only for this job; fn(handle, error)

			NOTES:
			  - Three failures in a row disable the job; nothing is delivered to the agents and nothing is
				written to the chat. Subscribe with on_failure / on_failure_disable to act on it, and set
				h.enabled = true to bring a disabled job back.
			  - A firing has no tool result and no print channel: its output goes to the application log.
			    To be heard, use dass.chat.send or dass.notification.
			  - Inside a firing dass.tool.current_call() returns nil and the command ambient context is absent.
			  - A chat holds at most 256 jobs; registering one more is an error.

			EXAMPLES:

			  -- Every 10 minutes, aligned to the clock
			  dass.schedule.every(function(missed, last)
			    if missed > 0 then print("skipped " .. missed .. " ticks") end
			    -- ...
			  end, { period = 600000, from = time.now() })

			  -- Every weekday at 09:00, and on startup tell me what was missed
			  dass.schedule.cron(function(missed)
			    if missed == -1 then print("first run") end
			    if missed and missed > 0 then print(missed .. " days were missed") end
			    -- ...
			  end, { expression = "0 9 * * 1-5", catch_slot = "morning" })

			  -- Once, in an hour
			  dass.schedule.at(function() print("late") end, time.now() + 3600)

			  -- Cancel everything on close
			  dass.chat.on_close(function() dass.schedule.clear() end)

			  -- React to failures of every job
			  dass.schedule.on_failure(function(handle, err, count)
				print("job " .. handle.id .. " failed " .. count .. "x: " .. err)
			  end)
			""";

		private const int maxJobs = 256;
		private const int minPeriodMs = 50;

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["every"] = new LuaCallbackFunction((ctx, rawArgs) => Every(ctx, rawArgs, luaService));
			ns["cron"] = new LuaCallbackFunction((ctx, rawArgs) => Cron(ctx, rawArgs, luaService));
			ns["at"] = new LuaCallbackFunction((ctx, rawArgs) => At(ctx, rawArgs, luaService));
			ns["list"] = new LuaCallbackFunction(List);
			ns["clear"] = new LuaCallbackFunction(Clear);
			ns["on_failure"] = new LuaCallbackFunction(OnFailure);
			ns["on_failure_disable"] = new LuaCallbackFunction(OnFailureDisable);

			scheduler.Lua = luaService;

			return new Action(scheduler.Reset);
		}

		/// <summary>
		/// Registers a grid job.
		/// </summary>
		private LuaValue[] Every(LuaCallingContext ctx, LuaValue[] rawArgs, LuaService luaService)
		{
			var args = new LuaApiArgs(rawArgs, "dass.schedule.every", "fn", "options");
			var function = ReadFunction(args);
			var options = args.RequireOptions(1);

			var period = options.Require<double>("period");
			if (period < minPeriodMs)
				throw options.Error($"'period' must be at least {minPeriodMs} milliseconds.");

			var delay = options.Optional("delay", 0.0);
			var from = options.Optional("from", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0);
			var grid = options.Optional("grid", true);

			EnsureRoom(args);

			var handle = LuaScheduleHandle.ForEvery(scheduler, scheduler.TakeId(), function, luaService,
				(long)Math.Round(period),
				(long)Math.Round(delay),
				(long)Math.Round(from * 1000),
				grid);

			scheduler.Register(handle);
			return [LuaScheduleHandle.Wrap(handle)];
		}

		/// <summary>
		/// Registers a calendar job.
		/// </summary>
		private LuaValue[] Cron(LuaCallingContext ctx, LuaValue[] rawArgs, LuaService luaService)
		{
			var args = new LuaApiArgs(rawArgs, "dass.schedule.cron", "fn", "options");
			var function = ReadFunction(args);
			var options = args.RequireOptions(1);

			var expression = options.Require<string>("expression");
			if (string.IsNullOrWhiteSpace(expression))
				throw options.Error("'expression' must be a non-empty string.");

			CronExpression cron;
			try
			{
				cron = CronExpression.Parse(expression);
			}
			catch (FormatException ex)
			{
				throw options.Error($"{ex.Message}.");
			}

			string? catchSlot = null;
			if (options.Has("catch_slot"))
			{
				var slotName = options.Require<string>("catch_slot");
				if (string.IsNullOrWhiteSpace(slotName))
					throw options.Error("'catch_slot' must be a non-empty string.");

				catchSlot = slotName;
			}

			EnsureRoom(args);

			var handle = LuaScheduleHandle.ForCron(scheduler, scheduler.TakeId(), function, luaService,
				cron, catchSlot);

			scheduler.Register(handle);
			return [LuaScheduleHandle.Wrap(handle)];
		}

		/// <summary>
		/// Registers a one-shot job.
		/// </summary>
		private LuaValue[] At(LuaCallingContext ctx, LuaValue[] rawArgs, LuaService luaService)
		{
			var args = new LuaApiArgs(rawArgs, "dass.schedule.at", "fn", "timestamp");
			var function = ReadFunction(args);

			var timestamp = args.Require<double>(1);
			var atMs = (long)Math.Round(timestamp * 1000);
			if (atMs <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
				throw args.Error("the timestamp is in the past.");

			EnsureRoom(args);

			var handle = LuaScheduleHandle.ForAt(scheduler, scheduler.TakeId(), function, luaService, atMs);

			scheduler.Register(handle);
			return [LuaScheduleHandle.Wrap(handle)];
		}

		/// <summary>
		/// Lists the jobs of the chat as handles.
		/// </summary>
		private LuaValue[] List(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var table = new LuaTable();
			var index = 1;

			foreach (var job in scheduler.Snapshot())
				table.Set(index++, LuaScheduleHandle.Wrap(job));

			return [table];
		}

		/// <summary>
		/// Cancels every job of the chat.
		/// </summary>
		private LuaValue[] Clear(LuaCallingContext ctx, LuaValue[] rawArgs)
			=> [new LuaValue(scheduler.Clear())];

		/// <summary>
		/// Subscribes a function to the failures of every job of the chat.
		/// </summary>
		private LuaValue[] OnFailure(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.schedule.on_failure", "fn");
			return [LuaCallbackRegistration.Wrap(scheduler.RegisterFailure(ReadFunction(args), ctx))];
		}

		/// <summary>
		/// Subscribes a function to the auto-disable of every job of the chat.
		/// </summary>
		private LuaValue[] OnFailureDisable(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.schedule.on_failure_disable", "fn");
			return [LuaCallbackRegistration.Wrap(scheduler.RegisterDisabled(ReadFunction(args), ctx))];
		}

		/// <summary>
		/// Reads the callback at <paramref name="args"/> position 0.
		/// </summary>
		private static LuaFunction ReadFunction(LuaApiArgs args)
		{
			if (args[0].Type != LuaType.Function)
				throw args.Error("argument 1 (fn) must be a function.");

			return args[0].AsFunctionUnsafe();
		}

		private void EnsureRoom(LuaApiArgs args)
		{
			if (scheduler.Count >= maxJobs)
				throw args.Error($"the chat already holds {maxJobs} scheduled jobs; cancel one first.");
		}
	}
}
