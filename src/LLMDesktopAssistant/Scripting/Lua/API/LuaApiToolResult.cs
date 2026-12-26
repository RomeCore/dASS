using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Manuals of the <c>tool_call</c> handle, published into the <c>dass.tool</c> namespace under the
	/// <c>dass-tool-result</c> owner.
	/// </summary>
	/// <remarks>
	/// The handle itself lives in <see cref="LuaToolCall"/>; the API part registers nothing of its own - it exists
	/// so the handle's contract has a manual of its own next to <c>dass.tool</c>.
	/// </remarks>
	[LuaApi(chatScoped: false)]
	public class LuaApiToolResult : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "dass-tool-result";

		/// <inheritdoc/>
		public override string Description => "Documents the tool_call handle: the result, status and attachments of one tool call, reached through dass.tool.current_call(), chat_message:tool_calls() and dass.tool.call().";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.dass-tool-result");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.dass-tool-result.description");

		/// <inheritdoc/>
		public override string? Namespace => "dass.tool";

		/// <inheritdoc/>
		public override string? Manuals => """
			--- tool_call - a handle over one tool call

			A tool_call handle wraps a single tool call. It is returned by:
			  - dass.tool.current_call() - the call the script is running inside (nil outside a call)
			  - chat_message:tool_calls() - the calls a message made
			  - dass.tool.call(name, args) - a nested script call

			The handle is live: every property writes straight into the call, so the card and the prompt see
			the change at once. Two handles are equal when they wrap the same call (`a == b`).

			PROPERTIES (read/write):

			  - content: string - the text the call produced
			  - use_markdown: boolean - whether content is rendered as Markdown
			  - structured: table or nil - the optional structured result
			  - status_icon: string or nil - an icon name from icon.list()
			  - status_title: string or nil - the status title shown next to the call name
			  - model_facing_notes: string or nil - the note the model reads together with the result
			  - title: string or nil - the title the call card shows (a chat tool call only)
			  - arguments: string - the model's intent as RAW JSON; decode it with
			    json.decode_tolerant(arguments) when you want a table
			  - progress: number or nil - the progress value (nil = indeterminate)
			  - progress_min: number - the minimum of the progress range (default 0)
			  - progress_max: number - the maximum of the progress range (default 1)

			PROPERTIES (read-only):

			  - id: string - the LLM API-specific tool call id (empty in a nested script call)
			  - name: string - the tool name
			  - status: string - the lifecycle status in kebab-case: "none", "pending", "queued",
			    "pre-executing", "waiting-for-approval", "execution-interrupted", "executing",
			    "success", "error", "rejected", "cancelled"
			  - success: boolean or nil - the script's verdict when it recorded one, otherwise derived
			    from the status: true for "success", false for "error", "rejected", "cancelled" and
			    "execution-interrupted", nil while the call is still running
			  - is_completed: boolean - true when the script recorded its verdict or the status is
			    terminal

			METHODS:

			--- call:write(text)
			  Appends a line of output to content. nil is a no-op.

			--- call:write_lines(lines)
			  Appends every string of a table as a line of output.

			--- call:complete([success])
			  Records the script's verdict (default true); the first verdict wins. The pipeline of the
			  running call turns it into the final status; a call taken from a message keeps the verdict
			  as an annotation of the call.

			--- call:clear()
			  Clears the content and detaches every attachment of the call, disposing them (a live
			  terminal goes away with its process).

			--- call:append_part(spec) -> additional_data
			  Appends one part - a chip with an optional payload - to the call. The spec table is the
			  same dass.chat.append_part() takes (title, icon, color, content, attachment, visible,
			  temporary, replacement_key).
			  Returns: additional_data (see print_namespace_manuals(dass.chat)).

			--- call:append_data(handle_or_value, [options]) -> additional_data
			  Appends one attachable handle (a 'uicontrol' from dass.ui.create_control() or a live
			  'terminal' from process.run_terminal()) or one custom value (a table, string, number,
			  boolean, function or image handle; functions come back without their upvalues).
			  Options: visible, temporary, replacement_key, and surface = "header" to place the payload
			  in the call card's header strip instead of the body. The rail, tab and overlay surfaces
			  exist on the chat only; a surface on custom data is an error.
			  Returns: additional_data (see print_namespace_manuals(dass.chat)).

			--- call:remove_data(key) -> boolean
			  Removes what the key names from the call: a 1-based index in the list list_data() returns,
			  a replacement_key string, an additional_data handle (every placement of its payload) or
			  the original uicontrol/terminal handle (everything it attached).
			  Returns: boolean - true when something was removed.

			--- call:list_data() -> table
			  Returns a SNAPSHOT array of additional_data handles attached to this call, in collection
			  order: parts, payloads of attachable handles and custom data. Engine-internal data is not
			  listed.

			--- call:get_data(key) -> additional_data or nil
			  Looks up one entry of this call by the same key remove_data() takes.
			  Returns: additional_data or nil when nothing matches. An argument of another type is an error.

			--- call:has_data(key) -> boolean
			  Whether get_data(key) would find an entry on this call.

			EXAMPLES:

			  -- Streaming output, progress and status of the running tool call
			  local call = dass.tool.current_call()
			  if call then
			    call.status_icon = "Download"
			    call.status_title = "Working..."
			    call.progress_min = 0
			    call.progress_max = 10
			    call.progress = 3
			    call:write("step 3 done")
			    call.structured = { ok = true }
			    call:complete(true)
			  end

			  -- Every call a message made, with its result
			  for _, c in ipairs(msg:tool_calls()) do
			    print(c.id, c.name, c.status, c.success, c.is_completed)
			    local args = json.decode_tolerant(c.arguments)
			    print(args and args.path, c.content)
			  end

			  -- A control rendered into the call card's header strip
			  local ui = dass.ui.create_control(xaml, vm)
			  dass.tool.current_call():append_data(ui, { surface = "header" })

			NOTES:
			  - The old set_/get_ functions (set_content, set_progress, get_progress, set_status,
			    set_structured, use_markdown(enabled), get, available, complete_with_success,
			    complete_with_error) are GONE: use the properties instead (content, structured,
			    use_markdown, status_icon, status_title, progress, progress_min, progress_max,
			    complete(success)).
			  - progress, progress_min and progress_max are independent: set the range first when it is
			    not 0..1, then the value.
			  - The additional_data handle is documented in print_namespace_manuals(dass.chat).
			""";

		/// <inheritdoc/>
		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
			=> null;
	}
}
