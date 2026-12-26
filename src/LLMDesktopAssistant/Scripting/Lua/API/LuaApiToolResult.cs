using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.MVVM.Additional;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.StructuredValues.Converters;
using Material.Icons;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for reactive tool result: <c>dass.tool.result.*</c>.
	/// Provides access to the current tool's result (see <see cref="LuaToolResult"/>)
	/// for streaming output, progress updates, status icons, and completion control.
	/// </summary>
	[LuaApi(chatScoped: false)]
	public class LuaApiToolResult : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "dass-tool-result";

		/// <inheritdoc/>
		public override string Description => "Writes output, progress, status and attachments into the result of the tool call that is running right now, through dass.tool.result.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.dass-tool-result");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.dass-tool-result.description");

		/// <inheritdoc />
		public override string? Namespace => "dass.tool.result";

		/// <inheritdoc />
		public override string? Manuals => """
			--- dass.tool.result - reactive tool result API

			Provides access to the current tool's reactive result for streaming
			output, progress updates, and completion control.
			Available only inside Lua scripts executed as tools or meta-tools.

			FUNCTIONS:
			
			--- dass.tool.result.available()
			  Checks whether a tool execution context is available (i.e. we are inside a running tool).
			  Returns: boolean - true if dass.tool.result functions can be used
			
			--- dass.tool.result.get()
			  Returns the current reactive result table, or nil if not in a tool context.
			  The returned table has fields (read-only):
			    - content: string - current accumulated output
			    - is_completed: boolean - whether execution has finished
			    - success: boolean or nil - result status (nil if not completed)
			    - progress: number or nil - current progress (nil = indeterminate)
			    - progress_min: number - minimum progress value (default 0.0)
			    - progress_max: number - maximum progress value (default 1.0)
			    - status_icon: string or nil - current status icon name
			    - status_title: string or nil - current status title
			    - use_markdown: boolean - whether content is rendered as Markdown

			--- dass.tool.result.write(line)
			  Appends a line of text to the result output.
			  Parameters:
			    - line: string - line to append

			--- dass.tool.result.write_lines(lines)
			  Appends multiple lines to the result output at once.
			  Parameters:
			    - lines: table - array of strings

			--- dass.tool.result.set_content(text)
			  Replaces the entire result content with the given text.
			  Parameters:
			    - text: string - new content

			--- dass.tool.result.set_progress(value, [min], [max])
			  Sets the progress of the tool execution with optional range limits.
			  Parameters:
			    - value: number or nil - progress value, or nil for indeterminate
			    - min: number (optional) - minimum progress value (default: 0.0)
			    - max: number (optional) - maximum progress value (default: 1.0)

			--- dass.tool.result.get_progress()
			  Returns the current progress value.
			  Returns: table with fields:
			    - value: number or nil - current progress (nil = indeterminate)
			    - min: number - minimum progress value
			    - max: number - maximum progress value

			--- dass.tool.result.set_status(icon, title)
			  Sets the status icon and title shown in the UI next to the tool name.
			  Parameters:
			    - icon: string - an icon name from icon.list() (e.g. "File", "Web", "Check", "Download")
			      Pass empty string or nil to keep current icon.
			    - title: string - status title text (e.g. "Downloading file...")
			      Pass empty string or nil to keep current title.

			--- dass.tool.result.set_structured(data)
			  Sets the structured result data (Lua table → JSON).
			  Parameters:
			    - data: table - structured data to return alongside text content

			--- dass.tool.result.append_part(spec) -> chat_part or nil
			  Appends one part - a compact chip with an optional payload - to the tool call.
			  'spec' is the same table dass.chat.append_part() takes: title, icon, color,
			  content (text this part also contributes to the MODEL-FACING tool result),
			  attachment (a native attachment, e.g. an image from image.load()/image.create()),
			  visible, temporary and replacement_key. 'content' and 'attachment' are mutually
			  exclusive; a handle that is not a native attachment goes to append_data().
			  Returns: chat_part (see print_namespace_manuals(dass.chat) for the handle) or nil outside a tool
			  execution context.

			--- dass.tool.result.append_data(handle, [options])
			  Appends ONE attachable handle to the tool result: a 'uicontrol' created by
			  dass.ui.create_control(), or a live 'terminal' from process.run_terminal().
			  The same handle can be appended more than once: every call shows the payload in its
			  own place, while the payload itself is shared.
			  Parameters:
				- handle: uicontrol or terminal - the attachable handle
				- options: table (optional) - 'visible' and 'temporary' (booleans),
				  'replacement_key' (a string; re-appending the same handle under the same key
				  changes nothing), and 'surface = "header"' to place the payload in the tool
				  card's header strip instead of the body. The rail, tab and overlay surfaces
				  exist on the chat only
			  Returns: nil
			  No-op if not in a tool execution context.

			--- dass.tool.result.remove_data(handle) -> boolean
			  Removes everything dass.tool.result.append_data() attached with this handle. A live
			  terminal goes away with its process.
			  Returns: boolean - true when something of this handle was attached to this call.
			  No-op (false) if not in a tool execution context.

			--- dass.tool.result.use_markdown(enabled)
			  Sets whether the result content should be rendered as Markdown.
			  Parameters:
			    - enabled: boolean - true to enable Markdown rendering

			--- dass.tool.result.complete([success])
			  Completes the tool execution. After calling this, further writes are ignored.
			  Parameters:
			    - success: boolean (optional) - true for success (default), false for error

			--- dass.tool.result.complete_with_success()
			  Completes the tool execution with success status.

			--- dass.tool.result.complete_with_error()
			  Completes the tool execution with error status.

			--- dass.tool.result.clear()
			  Clears the result content AND every attachment of the call, disposing them.
			  Removing a terminal attachment kills the process behind it.

			EXAMPLES:

			  -- Streaming output with progress
			  dass.tool.result.set_status("Download", "Downloading...")
			  dass.tool.result.set_progress(0.0)
			  dass.tool.result.write("Starting download...")
			  -- ... do work ...
			  dass.tool.result.set_progress(0.5)
			  dass.tool.result.write("Halfway there!")
			  -- ... more work ...
			  dass.tool.result.set_progress(1.0)
			  dass.tool.result.write("Done!")
			  dass.tool.result.complete_with_success()

			  -- Structured result
			  dass.tool.result.set_structured({
			    result = "ok",
			    items = { 1, 2, 3 },
			    metadata = {
			      source = "lua",
			      version = 2
			    }
			  })
			  dass.tool.result.complete(true)

			  -- Error case
			  dass.tool.result.set_status("Alert", "Something went wrong")
			  dass.tool.result.write("Error: " .. tostring(err))
			  dass.tool.result.complete_with_error()

			NOTES:
			  - All functions are no-ops if not in a tool execution context.
			  - After complete(), most setters become ineffective.
			  - Use icon.exists() and icon.list() to explore available icon names.
			""";

		private readonly LuaDataAttachmentDispatcher _dispatcher;

		/// <summary>
		/// Initializes a new instance of the <see cref="LuaApiToolResult"/> class.
		/// </summary>
		/// <param name="dispatcher">The attachment dispatcher used by <c>append_data</c>.</param>
		public LuaApiToolResult(LuaDataAttachmentDispatcher dispatcher)
		{
			_dispatcher = dispatcher;
		}

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["available"] = new LuaCallbackFunction(Available);
			ns["get"] = new LuaCallbackFunction(Get);
			ns["write"] = new LuaCallbackFunction(Write);
			ns["write_lines"] = new LuaCallbackFunction(WriteLines);
			ns["set_content"] = new LuaCallbackFunction(SetContent);
			ns["set_progress"] = new LuaCallbackFunction(SetProgress);
			ns["get_progress"] = new LuaCallbackFunction(GetProgress);
			ns["set_status"] = new LuaCallbackFunction(SetStatus);
			ns["set_structured"] = new LuaCallbackFunction(SetStructured);
			ns["append_part"] = new LuaCallbackFunction(AppendPart);
			ns["append_data"] = new LuaCallbackFunction(AppendData);
			ns["remove_data"] = new LuaCallbackFunction(RemoveData);
			ns["use_markdown"] = new LuaCallbackFunction(UseMarkdown);
			ns["complete"] = new LuaCallbackFunction(Complete);
			ns["complete_with_success"] = new LuaCallbackFunction(CompleteWithSuccess);
			ns["complete_with_error"] = new LuaCallbackFunction(CompleteWithError);
			ns["clear"] = new LuaCallbackFunction(Clear);
			return null;
		}

		private static LuaToolResult? GetResult(LuaCallingContext ctx)
		{
			return LuaExecutionContext.ToolResult;
		}

		private LuaValue[] Available(LuaCallingContext ctx, LuaValue[] args)
		{
			return [LuaValue.FromBoolean(GetResult(ctx) != null)];
		}

		private LuaValue[] Get(LuaCallingContext ctx, LuaValue[] args)
		{
			var result = GetResult(ctx);
			if (result == null)
				return [LuaValue.Nil];

			var table = new LuaTable();

			table["content"] = new LuaValue(result.Content);
			table["is_completed"] = LuaValue.FromBoolean(result.IsCompleted);
			table["success"] = result.IsCompleted
				? LuaValue.FromBoolean(result.Success == true)
				: LuaValue.Nil;
			table["progress"] = result.Progress.HasValue
				? new LuaValue(result.Progress.Value)
				: LuaValue.Nil;
			table["progress_min"] = new LuaValue(result.ProgressMin);
			table["progress_max"] = new LuaValue(result.ProgressMax);
			if (result.StatusIcon != null)
				table["status_icon"] = new LuaValue(result.StatusIcon.ToString()!);
			if (result.StatusTitle != null)
				table["status_title"] = new LuaValue(result.StatusTitle);
			table["use_markdown"] = LuaValue.FromBoolean(result.UseMarkdown);

			return [table];
		}

		private LuaValue[] Write(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var result = GetResult(ctx);
			if (result == null)
				return [LuaValue.Nil];

			var args = new LuaApiArgs(rawArgs, "dass.tool.result.write", "[text]");
			if (args.Optional<string>(0) is { } text)
				result.Write(text);

			return [LuaValue.Nil];
		}

		private LuaValue[] WriteLines(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var result = GetResult(ctx);
			if (result == null)
				return [LuaValue.Nil];

			var args = new LuaApiArgs(rawArgs, "dass.tool.result.write_lines", "[lines]");
			if (args.Optional<LuaTable>(0) is { } lines)
			{
				foreach (var value in lines.Values)
				{
					if (value.Type == LuaType.String)
						result.Write(value.AsStringUnsafe());
				}
			}

			return [LuaValue.Nil];
		}

		private LuaValue[] SetContent(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var result = GetResult(ctx);
			if (result == null)
				return [LuaValue.Nil];

			var args = new LuaApiArgs(rawArgs, "dass.tool.result.set_content", "[content]");
			if (args.Optional<string>(0) is { } text)
				result.SetContent(text);

			return [LuaValue.Nil];
		}

		private LuaValue[] SetProgress(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var result = GetResult(ctx);
			if (result == null)
				return [LuaValue.Nil];

			var args = new LuaApiArgs(rawArgs, "dass.tool.result.set_progress", "[value]", "[min]", "[max]");

			if (args.Count > 0)
			{
				var value = args[0];
				if (value.Type == LuaType.Number)
					result.SetProgress(value.AsNumberUnsafe());
				else if (value.IsNil)
					result.SetProgress(null);
			}

			if (args.Optional<double>(1) is { } minNum)
				result.SetProgress(result.Progress, minNum);
			if (args.Optional<double>(2) is { } maxNum)
				result.SetProgress(result.Progress, null, maxNum);

			return [LuaValue.Nil];
		}

		private LuaValue[] GetProgress(LuaCallingContext ctx, LuaValue[] args)
		{
			var result = GetResult(ctx);
			if (result == null)
				return [LuaValue.Nil];

			var table = new LuaTable();
			table["value"] = result.Progress.HasValue
				? new LuaValue(result.Progress.Value)
				: LuaValue.Nil;
			table["min"] = new LuaValue(result.ProgressMin);
			table["max"] = new LuaValue(result.ProgressMax);
			return [table];
		}

		private LuaValue[] SetStatus(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var result = GetResult(ctx);
			if (result == null)
				return [LuaValue.Nil];

			var args = new LuaApiArgs(rawArgs, "dass.tool.result.set_status", "[icon]", "[title]");

			if (args.Optional<string>(0) is { Length: > 0 } iconName)
			{
				try
				{
					var icon = VisualIconKind.Parse(iconName);
					result.SetStatusIcon(VisualIconDataHandler.Resolve(icon).IsOk ? icon : null);
				}
				catch
				{
					result.SetStatusIcon(null);
				}
			}

			if (args.Optional<string>(1) is { Length: > 0 } title)
				result.SetStatusTitle(title);

			return [LuaValue.Nil];
		}

		private LuaValue[] SetStructured(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var result = GetResult(ctx);
			if (result == null)
				return [LuaValue.Nil];

			var args = new LuaApiArgs(rawArgs, "dass.tool.result.set_structured", "[data]");
			if (args.Count > 0)
			{
				var data = args[0];
				if (data.Type == LuaType.Table || data.IsNil)
				{
					var jsonNode = data.ToConstNodeValue(tolerant: true).ToJsonNode();
					result.SetStructured(jsonNode);
				}
			}

			return [LuaValue.Nil];
		}

		private LuaValue[] AppendData(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			const string call = "dass.tool.result.append_data(handle, options)";

			var result = GetResult(ctx);
			if (result == null)
				return [LuaValue.Nil];

			var args = new LuaApiArgs(rawArgs, "dass.tool.result.append_data", "handle", "[options]");
			var handle = args[0].TryUnwrapUserData() ?? args[0];
			var options = LuaAttachmentDataOptions.Parse(args[1], call);
			var payload = _dispatcher.TryResolve(handle) ?? throw _dispatcher.CreateError(handle, call);
			var hostKind = result.Host is ToolCall
				? LuaAttachmentHostKind.ChatToolCall
				: LuaAttachmentHostKind.HeadlessToolCall;
			var item = options.Apply(payload, hostKind, call);

			// Re-appending a payload under its own key would replace and dispose the live object itself.
			if (!LuaAttachmentDataOptions.IsAlreadyAttached(result.Host, item))
				result.Host.AddAttachment(item);

			return [LuaValue.Nil];
		}

		private LuaValue[] RemoveData(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var result = GetResult(ctx);
			if (result == null)
				return [LuaValue.False];

			var args = new LuaApiArgs(rawArgs, "dass.tool.result.remove_data", "handle");
			var handle = args[0].TryUnwrapUserData() ?? args[0];

			var removed = _dispatcher.TryRemove(result.Host, handle);
			return [removed ? LuaValue.True : LuaValue.False];
		}

		private LuaValue[] UseMarkdown(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var result = GetResult(ctx);
			if (result == null)
				return [LuaValue.Nil];

			var args = new LuaApiArgs(rawArgs, "dass.tool.result.use_markdown", "[enabled]");
			if (args.Count > 0)
				result.UseMarkdown = args[0].Type == LuaType.Boolean && args[0].AsBooleanUnsafe();

			return [LuaValue.Nil];
		}

		private LuaValue[] Complete(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var result = GetResult(ctx);
			if (result == null)
				return [LuaValue.Nil];

			var args = new LuaApiArgs(rawArgs, "dass.tool.result.complete", "[success]");
			result.Complete(args.Optional(0, true));

			return [LuaValue.Nil];
		}

		private LuaValue[] CompleteWithSuccess(LuaCallingContext ctx, LuaValue[] args)
		{
			var result = GetResult(ctx);
			result?.Complete(true);
			return [LuaValue.Nil];
		}

		private LuaValue[] CompleteWithError(LuaCallingContext ctx, LuaValue[] args)
		{
			var result = GetResult(ctx);
			result?.Complete(false);
			return [LuaValue.Nil];
		}

		private LuaValue[] Clear(LuaCallingContext ctx, LuaValue[] args)
		{
			var result = GetResult(ctx);
			if (result is null)
				return [LuaValue.Nil];

			result.Clear();
			result.Host.ClearAttachments();
			return [LuaValue.Nil];
		}

		private LuaValue[] AppendPart(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var result = GetResult(ctx);
			if (result == null)
				return [LuaValue.Nil];

			var args = new LuaApiArgs(rawArgs, "dass.tool.result.append_part", "spec");
			var part = LuaAttachmentPartAppender.Append(result.Host, args[0],
				"dass.tool.result.append_part(spec)");

			return [LuaChatPart.Wrap(new LuaChatPart(result.Host, part))];
		}
	}
}
