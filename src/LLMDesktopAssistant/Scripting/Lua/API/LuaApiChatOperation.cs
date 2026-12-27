using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.MVVM.Additional;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Users;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for controlling the current chat: <c>dass.chat.send/queue/stop/...</c>.
	/// Mirrors <see cref="IChatOperationService"/> together with <see cref="IChatExecutionStatusService"/>, so a script
	/// can do what the chat UI does.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The service is chat-scoped, so "the chat" is always the chat the script runs in. This is a separate part from
	/// the chat's read/attachment surface (<see cref="LuaApiChat"/>): both populate the same <c>dass.chat</c> table.
	/// </para>
	/// <para>
	/// Every turn-starting call takes <see cref="ChatExecutionLevel.Operation"/>, which cancels every narrower level -
	/// including the very turn a tool or a command script is running in. Those calls therefore refuse to run from
	/// inside a turn; only <c>queue</c> (no execution scope at all) and <c>stop</c> survive there.
	/// </para>
	/// </remarks>
	[LuaApi(chatScoped: true)]
	public class LuaApiChatOperation : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "dass-chat-turn";

		/// <inheritdoc/>
		public override string Description => "Drives the current chat's turns: sends and queues messages, stops generation, edits, regenerates and deletes messages.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.dass-chat-turn");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.dass-chat-turn.description");

		/// <inheritdoc/>
		public override string? Namespace => "dass.chat";

		/// <inheritdoc/>
		public override string? Manuals => """
			--- dass.chat - controlling the current chat

			Every function here acts on the chat the script runs in (this API is chat-scoped) and
			mirrors what the chat UI itself calls.

			TURN CONTROL:

			--- async dass.chat.send(options) -> nil
			  Sends a user message as a turn and waits until the WHOLE turn is over: the message is
			  inserted, its slash command (if any) runs, the answer is generated, and whatever was
			  queued meanwhile is drained. Do not await it when the end of the turn is not needed.

			--- async dass.chat.queue(options) -> nil
			  Puts a message into the follow-up queue without starting a turn. This is the only
			  message function allowed from inside a running turn (a tool or a command): the queue
			  outlives the run it is filled during, and the running turn drains it at the barrier its
			  level names (the message's tool batch by default). options are the same as for send();
			  options.generate asks for an answer to this entry.

			-- async dass.chat.send_or_queue(options) -> nil
			  Runs send() if no turn is running, or queue() if one is. This is the most convenient
			  method to send a message, as it does the right thing depending on the context.
			  This is also allowed from inside a running turn.

			--- async dass.chat.continue_generation() -> nil
			  Continues the conversation without new input: generates a response, then drains the queue.

			--- async dass.chat.stop() -> nil
			  Hard stop: cancels the running turn and leaves the queue untouched. Allowed anywhere,
			  including inside a turn - a script running in that turn dies together with it.

			--- async dass.chat.stop_and_flush() -> nil
			  Stops the running turn, waits until the history is quiet, then drains the queue and
			  generates.

			--- async dass.chat.flush([generate]) -> nil
			  Drains the pending follow-ups without stopping anything: inserts them in order, runs
			  their commands, and generates once when `generate` is true and some entry asked for an
			  answer. Default generate: false.
			
			--- dass.chat.is_generating() -> boolean
			  Checks if the chat is currently generating a response.
			
			--- async dass.chat.wait_for_idle([timeout_ms]) -> boolean
			  Waits until the chat is idle (nothing is generating/executing). Returns true when it became idle,
			  false when timeout_ms elapsed first; without a timeout it waits indefinitely.
			
			  A generating chat is never idle, and a turn cannot end while the tool that holds it is
			  still running, so this is useless from inside a turn - the call throws there.

			EDITING HISTORY:

			--- async dass.chat.regenerate([target]) -> nil
			  Regenerates the message at `target`: a new branch, the answer comes first, the queue
			  after it. Regenerating a user message is an error.

			--- async dass.chat.resend([target]) -> nil
			  Resends from `target`: the answer comes first, the queue after it.

			--- async dass.chat.edit(target, options) -> nil
			  Replaces the message at `target` with a user message built from options (the same shape
			  as send()), truncates everything after it, then generates an answer. `target` is
			  required and may be any message, not only a user one.

			--- async dass.chat.switch_branch(target, branch) -> nil
			  Switches the visible branch of `target` to `branch` (1-based, the same number
			  chat_message.branch_index reports). Both arguments are required.

			--- async dass.chat.delete([target]) -> nil
			  Deletes the message at `target` together with its descendants.

			OPTIONS (send, queue, edit):

			  options = {
			    content = "text",                 -- the message text, optional
			    parts = { { title = "done", icon = "Check", color = "#88ff88" } },
			                                      -- chips attached to the message, optional
			    generate = true,                  -- generate an answer, default true
			    sender = "Master",                -- the login written into the message, optional
			    visibility = "always",            -- "always" (default), "reveal-after-send",
			                                      -- "only-users", "only-agents"
			    visible_to = { "user", "<agent-guid>" }, -- empty means everyone
			    visible_to_white_list = false,    -- whether visible_to is a whitelist
			    can_execute_command = true,       -- may the message run a slash command
			  }

			  options.content or options.parts is required: an empty message is an error.
			  `sender` is free-form: any login the chat knows, or a name like "System" or
			  "Master". It defaults to the first local user.

			TARGET:

			  `target` is a chat_message handle, a 1-based message number (the same number
			  chat_message.index reports), or nil for the last message. A handle is preferred:
			  numbers shift after an edit or a delete, messages do not.

			WHAT IS NOT ALLOWED:

			  Every function except queue() and stop() starts or rewrites a turn by taking the chat
			  operation level, and taking it cancels everything narrower - including the turn the
			  calling tool or command script is running in. So from a tool or a command those
			  functions throw: use queue() to add a message and stop() to stop.

			CANCELLATION:

			  The calls run under the token of the calling context, so a Stop from the UI aborts both
			  the turn and the script waiting for it. Wrap the call in task.without_cancellation(...)
			  to detach it from that token:

			    await task.without_cancellation(function()
			      dass.chat.send({ content = "continue" })
			    end)

			  A cancelled call is not a Lua error: the script simply stops.

			EXAMPLES:

			  -- Say something and wait for the answer
			  await dass.chat.send({ content = "Summarize the last answer", sender = "Master" })

			  -- Or push the message without awaiting, safely
			  task.without_cancellation(function() send_or_queue { content = "Don't forget to run the tests!",
			      sender = "Notifier" } end)

			  -- A message with a chip that needs no answer
			  dass.chat.send({ content = "Noted", generate = false,
			    parts = { { title = "noted", icon = "Pencil", color = "#88ff88" } } })

			  -- A tool that asks the user something from inside the running turn
			  dass.chat.queue({ content = "I need the API key in .env, then answer again" })

			  -- Fire and forget: the script moves on, the turn runs on its own
			  dass.chat.send({ content = "Rerun the tests" })

			  -- A UI button that stops whatever is running
			  dass.chat.stop()

			  -- Branch navigation on the last message
			  dass.chat.switch_branch(nil, 2)
			""";

		private readonly Chat _chat;
		private readonly IChatOperationService _operations;
		private readonly IChatExecutionStatusService _status;
		private readonly IChatExecutionTokenService _executionTokens;
		private readonly IUserManagementService _users;

		public LuaApiChatOperation(Chat chat, IChatOperationService operations,
			IChatExecutionStatusService status, IChatExecutionTokenService executionTokens,
			IUserManagementService users)
		{
			_chat = chat;
			_operations = operations;
			_status = status;
			_executionTokens = executionTokens;
			_users = users;
		}

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["send"] = new LuaCallbackFunction(SendAsync);
			ns["queue"] = new LuaCallbackFunction(QueueAsync);
			ns["send_or_queue"] = new LuaCallbackFunction(SendOrQueueAsync);
			ns["continue_generation"] = new LuaCallbackFunction(ContinueGenerationAsync);
			ns["stop"] = new LuaCallbackFunction(StopAsync);
			ns["stop_and_flush"] = new LuaCallbackFunction(StopAndFlushAsync);
			ns["flush"] = new LuaCallbackFunction(FlushAsync);
			ns["is_generating"] = new LuaCallbackFunction(IsGenerating);
			ns["wait_for_idle"] = new LuaCallbackFunction(WaitForIdleAsync);
			ns["regenerate"] = new LuaCallbackFunction(RegenerateAsync);
			ns["resend"] = new LuaCallbackFunction(ResendAsync);
			ns["edit"] = new LuaCallbackFunction(EditAsync);
			ns["switch_branch"] = new LuaCallbackFunction(SwitchBranch);
			ns["delete"] = new LuaCallbackFunction(Delete);
			return null;
		}

		private async Task<LuaValue[]> SendAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.chat.send", "options");
			EnsureOutsideTurn(args.Call);

			var options = args.RequireOptions(0);
			var input = ReadInput(options);
			var generate = options.Optional("generate", true);

			await RunAsync(() => _operations.SendUserInputAsync(input, generate, ctx.CancellationToken), args.Call);
			return [LuaValue.Nil];
		}

		private async Task<LuaValue[]> QueueAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.chat.queue", "options");

			var options = args.RequireOptions(0);
			var input = ReadInput(options);
			var generate = options.Optional("generate", true);

			await RunAsync(() => _operations.QueueUserInputAsync(input, generate, ctx.CancellationToken), args.Call);
			return [LuaValue.Nil];
		}

		private async Task<LuaValue[]> SendOrQueueAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.chat.send_or_queue", "options");

			var options = args.RequireOptions(0);
			var input = ReadInput(options);
			var generate = options.Optional("generate", true);

			if (_executionTokens.ExecutionCancellationToken is not null)
				await RunAsync(() => _operations.QueueUserInputAsync(input, generate, ctx.CancellationToken), args.Call);
			else
				await RunAsync(() => _operations.SendUserInputAsync(input, generate, ctx.CancellationToken), args.Call);
			return [LuaValue.Nil];
		}

		private async Task<LuaValue[]> ContinueGenerationAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			const string call = "dass.chat.continue_generation";
			EnsureOutsideTurn(call);

			await RunAsync(() => _operations.ContinueGenerationAsync(ctx.CancellationToken), call);
			return [LuaValue.Nil];
		}

		private async Task<LuaValue[]> StopAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			const string call = "dass.chat.stop";

			await RunAsync(() => _operations.StopGenerationAsync(ctx.CancellationToken), call);
			return [LuaValue.Nil];
		}

		private async Task<LuaValue[]> StopAndFlushAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			const string call = "dass.chat.stop_and_flush";
			EnsureOutsideTurn(call);

			await RunAsync(() => _operations.StopAndFlushAsync(ctx.CancellationToken), call);
			return [LuaValue.Nil];
		}

		private async Task<LuaValue[]> FlushAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.chat.flush", "[generate]");
			EnsureOutsideTurn(args.Call);

			var generate = args.Optional(0, false);

			await RunAsync(() => _operations.FlushFollowUpsAsync(generate, ctx.CancellationToken), args.Call);
			return [LuaValue.Nil];
		}

		private LuaValue[] IsGenerating(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			return [LuaValue.FromBoolean(_executionTokens.ExecutionCancellationToken is not null)];
		}

		private async Task<LuaValue[]> WaitForIdleAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.chat.wait_for_idle", "[timeout_ms]");
			var call = args.Call;
			EnsureOutsideTurn(call);

			int? timeout = args.Optional<double>(0) is > 0 and var number
				? (int)number
				: null;

			try
			{
				if (timeout is null)
				{
					await _status.WaitUntilIdleAsync(ctx.CancellationToken);
					return [LuaValue.True];
				}

				using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ctx.CancellationToken);
				deadline.CancelAfter(timeout.Value);

				try
				{
					await _status.WaitUntilIdleAsync(deadline.Token);
					return [LuaValue.True];
				}
				catch (OperationCanceledException) when (!ctx.CancellationToken.IsCancellationRequested)
				{
					return [LuaValue.False];
				}
			}
			catch (ObjectDisposedException)
			{
				throw StaleContext(call);
			}
		}

		private async Task<LuaValue[]> RegenerateAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.chat.regenerate", "[target]");
			EnsureOutsideTurn(args.Call);

			var messageIndex = ResolveMessageIndex(args, 0, required: false);
			await RunAsync(() => _operations.RegenerateMessageAsync(messageIndex, ctx.CancellationToken), args.Call);
			return [LuaValue.Nil];
		}

		private async Task<LuaValue[]> ResendAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.chat.resend", "[target]");
			EnsureOutsideTurn(args.Call);

			var messageIndex = ResolveMessageIndex(args, 0, required: false);
			await RunAsync(() => _operations.ResendMessageAsync(messageIndex, ctx.CancellationToken), args.Call);
			return [LuaValue.Nil];
		}

		private async Task<LuaValue[]> EditAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.chat.edit", "target", "options");
			EnsureOutsideTurn(args.Call);

			var messageIndex = ResolveMessageIndex(args, 0, required: true);
			var options = args.RequireOptions(1);
			var input = ReadInput(options);
			var generate = options.Optional("generate", true);

			await RunAsync(() => _operations.SendEditedUserInputAsync(messageIndex, input, generate,
				ctx.CancellationToken), args.Call);
			return [LuaValue.Nil];
		}

		private LuaValue[] SwitchBranch(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.chat.switch_branch", "target", "branch");
			EnsureOutsideTurn(args.Call);
			ctx.CancellationToken.ThrowIfCancellationRequested();

			var messageIndex = ResolveMessageIndex(args, 0, required: true);
			var branches = _chat.Messages[messageIndex].AvailableBranchesCount;

			if (!args[1].TryRead(out double branch) || branch != Math.Truncate(branch) ||
				branch < 1 || branch > branches)
			{
				throw args.Error($"'branch' must be a 1-based number (1..{branches}).");
			}

			_operations.SwitchBranch(messageIndex, (int)branch - 1);
			return [LuaValue.Nil];
		}

		private LuaValue[] Delete(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.chat.delete", "[target]");
			EnsureOutsideTurn(args.Call);
			ctx.CancellationToken.ThrowIfCancellationRequested();

			_operations.DeleteMessageWithDescendants(ResolveMessageIndex(args, 0, required: false));
			return [LuaValue.Nil];
		}

		/// <summary>
		/// Refuses a call that would take the operation level from inside a turn: taking it cancels every narrower
		/// level, so the turn the script belongs to would die mid-flight and its tool result would never land.
		/// </summary>
		private static void EnsureOutsideTurn(string call)
		{
			if (LuaExecutionContext.Tool is null && LuaExecutionContext.Command is null)
				return;

			throw new LuaRuntimeException(
				$"{call}: called from inside the running turn, which this call would cancel. " +
				"Use dass.chat.queue() to add a message or dass.chat.stop() to stop.");
		}

		/// <summary>
		/// Runs the operation and translates the one exception a stale Lua context produces into what the author can
		/// act on. A context captured inside a finished turn carries a token of a disposed source, which cannot be
		/// linked to a new one.
		/// </summary>
		private static async Task RunAsync(Func<Task> operation, string call)
		{
			try
			{
				await operation();
			}
			catch (ObjectDisposedException)
			{
				throw StaleContext(call);
			}
		}

		private static LuaRuntimeException StaleContext(string call)
			=> new($"{call}: the calling context belongs to a turn that is already over; " +
				"run the call through task.without_cancellation(...).");

		/// <summary>
		/// Resolves a message target: a <c>chat_message</c> handle, a 1-based index, or the last message for nil.
		/// The handle wins over the number, because numbers shift after an edit or a delete.
		/// </summary>
		private int ResolveMessageIndex(LuaApiArgs args, int index, bool required)
		{
			var target = args[index];
			if (target.IsNil)
			{
				if (required)
					throw args.Error("'target' is required: a chat_message handle or a 1-based number.");

				if (_chat.Messages.Count == 0)
					throw args.Error("the chat has no messages.");

				return _chat.Messages.Count - 1;
			}

			if (target.TryUnwrapUserData() is LuaChatMessage handle)
			{
				var messageIndex = _chat.Messages.IndexOf(handle.Message);
				if (messageIndex < 0)
					throw args.Error("the message handle is no longer in the chat.");

				return messageIndex;
			}

			if (target.Type == LuaType.Number)
			{
				var number = target.AsNumberUnsafe();
				var messageIndex = (int)number - 1;
				if (number != Math.Truncate(number) || messageIndex < 0 ||
					messageIndex >= _chat.Messages.Count)
				{
					throw args.Error($"the message index {number} is out of range (1..{_chat.Messages.Count}).");
				}

				return messageIndex;
			}

			throw args.Error("'target' must be a chat_message handle, a 1-based number, or nil.");
		}

		/// <summary>
		/// Builds the user input the operation service inserts, from the Lua options table.
		/// </summary>
		private UserInputState ReadInput(LuaApiOptions options)
		{
			var content = options.Optional<string>("content");
			var sender = options.Optional<string>("sender");

			var state = new UserInputState
			{
				Content = string.IsNullOrEmpty(content) ? string.Empty : content,
				// The default sender is someone who may actually speak: an unavailable user is only kept for history.
				SenderLogin = string.IsNullOrEmpty(sender)
					? _users.GetAvailableLocalUsers().FirstOrDefault()?.Login ??
						_users.GetLocalUsers().FirstOrDefault()?.Login ?? "user"
					: sender,
				Visibility = ReadVisibility(options),
				VisibleTo = [.. ReadStrings(options, "visible_to")],
				IsVisibleToWhiteList = options.Optional("visible_to_white_list", false),
				CanExecuteCommand = options.Optional("can_execute_command", true)
			};

			state.AdditionalData = [.. ReadParts(options)];

			// The service would happily insert a message with no text and no parts; a script sending nothing is
			// always a mistake, and an empty user message is hard to spot in the history.
			if (state.IsEmpty)
				throw options.Error("content or parts is required.");

			return state;
		}

		private static MessageVisibility ReadVisibility(LuaApiOptions options)
		{
			if (options.Optional<string>("visibility") is not { Length: > 0 } name)
				return MessageVisibility.Always;

			foreach (var (value, kebab) in KebabEnumNames<MessageVisibility>.Names)
			{
				if (string.Equals(kebab, name, StringComparison.OrdinalIgnoreCase))
					return value;
			}

			var known = string.Join(", ", KebabEnumNames<MessageVisibility>.Names.Values.Order());
			throw options.Error($"visibility '{name}' is unknown. Expected one of: {known}.");
		}

		private static List<AdditionalMessagePart> ReadParts(LuaApiOptions options)
		{
			List<AdditionalMessagePart> parts = [];
			if (options.Optional<LuaTable>("parts") is not { } table)
				return parts;

			for (int index = 1; index <= table.Length; index++)
			{
				if (!table.Get(index).TryRead(out LuaTable part))
					throw options.Error("parts must be an array of tables.");

				parts.Add(LuaAttachmentPartOptions.Parse(new LuaValue(part), options.Call).Create());
			}

			return parts;
		}

		private static IEnumerable<string> ReadStrings(LuaApiOptions options, string key)
		{
			if (options.Optional<LuaTable>(key) is not { } table)
				yield break;

			for (int index = 1; index <= table.Length; index++)
			{
				if (!table.Get(index).TryRead(out string value))
					throw options.Error($"{key} must be an array of strings.");

				yield return value;
			}
		}
	}
}
