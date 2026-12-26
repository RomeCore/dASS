using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Controls.Icons;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.StructuredValues.Converters;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Support;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// A live handle over one <see cref="IToolCall"/>, exposed to Lua as the <c>tool_call</c> userdata.
	/// </summary>
	/// <remarks>
	/// The handle writes straight into the call, so a script sees the same object the card binds to and the prompt
	/// reads. It serves both the call that is running right now (<c>dass.tool.current_call()</c>), the calls of a
	/// message (<c>chat_message:tool_calls()</c>) and a nested script call (<c>dass.tool.call()</c>).
	/// </remarks>
	public sealed class LuaToolCall
	{
		private readonly IToolCall _call;
		private readonly LuaDataAttachmentDispatcher _dispatcher;

		private LuaToolCall(IToolCall call, LuaDataAttachmentDispatcher dispatcher)
		{
			_call = call;
			_dispatcher = dispatcher;
		}

		/// <summary>
		/// Wraps a tool call into a <c>tool_call</c> userdata.
		/// </summary>
		/// <param name="call">The call the handle writes into.</param>
		/// <param name="dispatcher">The attachment dispatcher used by the data methods.</param>
		/// <returns>The userdata wrapping the handle.</returns>
		[LuaHidden]
		public static LuaUserData Wrap(IToolCall call, LuaDataAttachmentDispatcher dispatcher)
			=> new(new LuaToolCall(call, dispatcher), "tool_call")
			{
				Metatable = UserDataMetatableGenerator.GetOrCreate(typeof(LuaToolCall))
			};

		/// <summary>
		/// Gets the id the LLM API bound the call by.
		/// </summary>
		public string Id => _call.ToolCallId;

		/// <summary>
		/// Gets the name of the called tool, after alias resolution.
		/// </summary>
		public string Name => _call.ToolName;

		/// <summary>
		/// Gets the kebab-case lifecycle status of the call, e.g. <c>"executing"</c> or <c>"success"</c>.
		/// </summary>
		public string Status => KebabEnumNames<ToolStatus>.Serialize(_call.Status) ?? "none";

		/// <summary>
		/// Gets whether the call is finished: the script recorded its verdict or the status is terminal.
		/// </summary>
		public bool IsCompleted => LuaScriptToolVerdict.Find(_call) is not null || _call.Status.IsTerminal();

		/// <summary>
		/// Gets the call's outcome: the script's verdict when it recorded one, otherwise derived from the status
		/// (<see langword="null"/> while the call is still running).
		/// </summary>
		public bool? Success
		{
			get
			{
				if (LuaScriptToolVerdict.Find(_call) is { } verdict)
					return verdict.Success;

				if (_call.Status == ToolStatus.Success)
					return true;

				return _call.Status.IsTerminal() ? false : null;
			}
		}

		/// <summary>
		/// Gets or sets the model's intent as a raw JSON string; decode it with <c>json.decode_tolerant</c> for a table.
		/// </summary>
		public string Arguments
		{
			get => _call.Arguments;
			set => _call.Arguments = value;
		}

		/// <summary>
		/// Gets or sets the localized title the call card shows.
		/// </summary>
		public string? Title
		{
			get => _call is ToolCall chatCall ? chatCall.Title?.Value : null;
			set
			{
				if (_call is not ToolCall chatCall)
					throw new LuaRuntimeException("tool_call.title: only a chat tool call has a title.");

				chatCall.Title = string.IsNullOrWhiteSpace(value) ? null : Locale.GetConstKey(value);
			}
		}

		/// <summary>
		/// Gets or sets the text the call produced.
		/// </summary>
		public string Content
		{
			get => _call.ResultContent ?? string.Empty;
			set => _call.ResultContent = value;
		}

		/// <summary>
		/// Gets or sets whether <see cref="Content"/> is Markdown.
		/// </summary>
		public bool UseMarkdown
		{
			get => _call.UseMarkdown;
			set => _call.UseMarkdown = value;
		}

		/// <summary>
		/// Gets or sets the structured result, or <c>nil</c> when the call has none.
		/// </summary>
		public LuaValue Structured
		{
			get => _call.StructuredResult.ToConstNodeValue().ToLuaValue();
			set => _call.StructuredResult = value.IsNil ? null : value.ToConstNodeValue(tolerant: true).ToJsonNode();
		}

		/// <summary>
		/// Gets or sets the status icon shown next to the call title; a name from <c>icon.list()</c> or <c>nil</c>.
		/// </summary>
		public string? StatusIcon
		{
			get => _call.StatusIcon is { IsNone: false } icon ? icon.ToString() : null;
			set
			{
				if (string.IsNullOrWhiteSpace(value))
				{
					_call.StatusIcon = null;
					return;
				}

				try
				{
					var kind = VisualIconKind.Parse(value);
					_call.StatusIcon = VisualIconDataHandler.Resolve(kind).IsOk ? kind : null;
				}
				catch
				{
					_call.StatusIcon = null;
				}
			}
		}

		/// <summary>
		/// Gets or sets the status title shown next to the call title.
		/// </summary>
		public string? StatusTitle
		{
			get => _call.StatusTitle;
			set => _call.StatusTitle = value;
		}

		/// <summary>
		/// Gets or sets the note the model reads together with the result.
		/// </summary>
		public string? ModelFacingNotes
		{
			get => _call.ModelFacingNotes;
			set => _call.ModelFacingNotes = value;
		}

		/// <summary>
		/// Gets or sets the progress value, or <c>nil</c> for indeterminate progress.
		/// </summary>
		public double? Progress
		{
			get => _call.Progress;
			set => _call.Progress = value;
		}

		/// <summary>
		/// Gets or sets the minimum of the progress range.
		/// </summary>
		public double ProgressMin
		{
			get => _call.MinProgress;
			set => _call.MinProgress = value;
		}

		/// <summary>
		/// Gets or sets the maximum of the progress range.
		/// </summary>
		public double ProgressMax
		{
			get => _call.MaxProgress;
			set => _call.MaxProgress = value;
		}

		/// <summary>
		/// Appends one line of output to the call's content.
		/// </summary>
		/// <param name="text">The line to append; <c>nil</c> is a no-op.</param>
		public void Write(LuaValue text)
		{
			if (text.IsNil)
				return;

			if (!text.TryRead<string>(out var line))
				throw new LuaRuntimeException("tool_call:write: text must be a string.");

			_call.AppendResultLine(line);
		}

		/// <summary>
		/// Appends every string of a table as a line of output.
		/// </summary>
		/// <param name="lines">The table of lines; <c>nil</c> is a no-op.</param>
		public void WriteLines(LuaValue lines)
		{
			if (lines.IsNil)
				return;

			if (!lines.TryRead<LuaTable>(out var table))
				throw new LuaRuntimeException("tool_call:write_lines: lines must be a table of strings.");

			foreach (var value in table.Values)
				if (value.Type == LuaType.String)
					_call.AppendResultLine(value.AsStringUnsafe());
		}

		/// <summary>
		/// Records the script's verdict on the call; the first verdict wins.
		/// </summary>
		/// <param name="success">Whether the call should be reported as successful; <c>nil</c> means <c>true</c>.</param>
		public void Complete(LuaValue success = default)
		{
			var value = true;
			if (!success.IsNil && !success.TryRead(out value))
				throw new LuaRuntimeException("tool_call:complete: success must be a boolean or nil.");

			LuaScriptToolVerdict.Record(_call, value);
		}

		/// <summary>
		/// Clears the result content and detaches every attachment of the call, disposing them.
		/// </summary>
		public void Clear()
		{
			_call.ResultContent = null;
			_call.ClearAttachments();
		}

		/// <summary>
		/// Appends one part (a chip with an optional payload) to the call.
		/// </summary>
		/// <param name="spec">The spec table; see <c>append_part</c>.</param>
		/// <returns>The <c>additional_data</c> handle of the part.</returns>
		public LuaUserData AppendPart(LuaValue spec)
			=> LuaAdditionalDataAppender.AppendPart(_call, spec, "tool_call:append_part(spec)");

		/// <summary>
		/// Appends one attachable handle or one custom value to the call.
		/// </summary>
		/// <param name="value">The attachable handle, or the value to store as data.</param>
		/// <param name="options">The options table, or <c>nil</c>.</param>
		/// <returns>The <c>additional_data</c> handle of the attached entry.</returns>
		public LuaUserData AppendData(LuaValue value, LuaValue options = default)
		{
			var hostKind = _call is ToolCall ? LuaAttachmentHostKind.ChatToolCall : LuaAttachmentHostKind.HeadlessToolCall;
			return LuaAdditionalDataAppender.AppendData(_call, _dispatcher, value, options, hostKind,
				"tool_call:append_data(value, options)");
		}

		/// <summary>
		/// Removes what the key names from the call: all placements of an <c>additional_data</c> handle's payload,
		/// the original attachable handle's payload, the entry an index names, or every entry carrying a key.
		/// </summary>
		/// <param name="key">A 1-based index, a replacement key, an <c>additional_data</c> handle or an attachable handle.</param>
		/// <returns><see langword="true"/> when something was removed.</returns>
		public bool RemoveData(LuaValue key)
			=> LuaAttachmentListing.Remove(_call, _dispatcher, key, "tool_call:remove_data(key)");

		/// <summary>
		/// Lists the entries a script may see on this call, in collection order.
		/// </summary>
		/// <returns>An array of <c>additional_data</c> handles.</returns>
		public LuaTable ListData()
		{
			var table = new LuaTable();
			var index = 1;
			foreach (var entry in LuaAttachmentListing.Collect(_call))
				table.Set(index++, LuaAdditionalData.Wrap(_call, entry));

			return table;
		}

		/// <summary>
		/// Looks up one entry of this call by index, replacement key or handle.
		/// </summary>
		/// <param name="key">A 1-based index, a replacement key, an <c>additional_data</c> handle or an attachable handle.</param>
		/// <returns>The <c>additional_data</c> handle, or <c>nil</c> when nothing matches.</returns>
		public LuaUserData? GetData(LuaValue key)
		{
			var entry = LuaAttachmentListing.Find(_call, _dispatcher, key, "tool_call:get_data(key)");
			return entry is null ? null : LuaAdditionalData.Wrap(_call, entry);
		}

		/// <summary>
		/// Checks whether this call holds an entry the key names.
		/// </summary>
		/// <param name="key">A 1-based index, a replacement key, an <c>additional_data</c> handle or an attachable handle.</param>
		/// <returns><see langword="true"/> when the entry is attached.</returns>
		public bool HasData(LuaValue key)
			=> LuaAttachmentListing.Find(_call, _dispatcher, key, "tool_call:has_data(key)") is not null;

		/// <summary>
		/// Determines whether two handles wrap the same tool call.
		/// </summary>
		/// <param name="other">The other operand of the comparison.</param>
		/// <returns><see langword="true"/> when both handles stand for the same call.</returns>
		[LuaMetamethod("__eq")]
		public bool IsSameCall(object? other)
			=> other is LuaToolCall handle && ReferenceEquals(handle._call, _call);

		/// <summary>
		/// Describes the handle for <c>tostring()</c>.
		/// </summary>
		/// <returns>The short description, e.g. <c>tool_call[web-search]</c>.</returns>
		[LuaMetamethod("__tostring")]
		public string Describe() => $"tool_call[{_call.ToolName}]";
	}
}
