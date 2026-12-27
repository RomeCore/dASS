using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for managing the current chat: <c>dass.chat.*</c>.
	/// The service is chat-scoped, so "the chat" is always the chat the script runs in.
	/// </summary>
	/// <remarks>
	/// <see cref="GetMessages"/> returns a <em>snapshot</em> of the active branch's messages as a plain array of
	/// <c>chat_message</c> userdata (see <see cref="LuaChatMessage"/>). The array never re-points under the script -
	/// reactivity in Lua would leak side effects with no payoff - while each message handle stays live and writable.
	/// </remarks>
	[LuaApi(chatScoped: true)]
	public class LuaApiChat : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "dass-chat";

		/// <inheritdoc/>
		public override string Description => "Reads the current chat (messages, title, topic), gives access to the input buffers and attaches chips, data handles and custom data to the chat, its messages and its input.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.dass-chat");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.dass-chat.description");

		/// <inheritdoc/>
		public override string? Namespace => "dass.chat";

		/// <inheritdoc/>
		public override string? Manuals => """
			--- dass.chat - managing the current chat

			The current chat is the chat the script runs in (this API is chat-scoped).

			FUNCTIONS:

			--- dass.chat.get_messages() -> table
			  Returns a SNAPSHOT array of the active branch's messages, in order.
			  Each entry is a mutable 'chat_message' handle (see below). The array itself
			  does not react to later chat changes; the handles inside it stay live.

			--- dass.chat.get_title() -> string
			  Returns the chat title.

			--- dass.chat.get_topic() -> string
			  Returns the chat topic.

			--- dass.chat.current_message() -> chat_message or nil
			  Returns the message the running flow belongs to: the assistant message currently
			  being generated. Outside such a window (no generation in progress) it returns
			  nil.

			--- dass.chat.append_part(spec) -> additional_data
			  Appends one part - a compact chip with an optional payload - to the chat itself,
			  not to a message.

			  Parameters:
			    - spec: table - the part, every field optional:
			      title: string - the chip label
			      icon: string - an icon name from icon.list()
			      color: string - a hex accent color, e.g. "#ff88cc"
			      content: string - text this part also contributes to the MODEL-FACING
			        content of the host (the chat, the message or the tool result)
			      attachment: handle - a native attachment (e.g. an image from
			        image.load()/image.create())
			      visible: boolean - show the chip (default true)
			      temporary: boolean - do not persist the part (default false)
			      replacement_key: string - update the part already carrying this key

			  'content' and 'attachment' are mutually exclusive: a part is either text or an
			  attachment. A part with neither is a plain chip. The table describes the part
			  WHOLE: a field you leave out gets its default, also when the call updates a part
			  that already exists. An unknown key, a wrong value type or a handle that is not a
			  native attachment is an error - a control or a terminal goes to append_data().

			  Returns: additional_data - the handle of the appended part (see below).

			--- dass.chat.append_data(handle_or_value, [options]) -> additional_data
			  Appends ONE entry to the chat.

			  The first argument is either an ATTACHABLE HANDLE or a CUSTOM VALUE:
			    - an attachable handle: a 'uicontrol' from dass.ui.create_control(), or a live
			      'terminal' from process.run_terminal(). The same handle can be appended more
			      than once: every call shows the payload in its own place, while the payload
			      itself is shared, so ui:set_axaml() re-renders every copy of it.
			    - a custom value: a table, string, number, boolean, function or image handle.
				  The value is stored as a snapshot (it survives a chat reload); images travel
				  as images and functions come back as callable functions WITHOUT their
				  upvalues, with everything else a function value cannot carry (an API
				  callback) coming back missing. Custom data renders nothing, so it defaults
				  to visible = false, and it has no surface. This is NOT the place for a
				  script's own keyed state - store.* (store.chat, store.session) is; a custom
				  value is an additional-data ENTRY that belongs to this host item (see the
				  note under ADDITIONAL_DATA HANDLE).

			  Parameters:
			    - options: table (optional) - where the payload is shown and how it behaves:
			      surface: string - "rail" puts the payload on the input rail, "overlay" opens
			        it in a floating window over the messages, "tab" adds a tab to the chat
			        header and shows the payload under it, over the conversation
			      horizontal: string - "left" or "right" (rail only, default "left")
			      vertical: string - "top" or "bottom" (rail only, default "bottom")
			      title: string - the title of the window, or of the tab (overlay, tab)
			      icon: string - the icon of the tab, or of the window header and its tray row, a
			        material icon name like "Console" (overlay, tab)
			      closeable: boolean - the user may close the window or the tab, which REMOVES it
			        from the chat and disposes the payload: a live terminal goes away with its
			        process (overlay, tab; default false)
			      state: string - "normal", "collapsed" or "hidden" (overlay only): the state a
			        window starts in; an existing window keeps the state it has on a re-append
			        under the same replacement_key, the same way it keeps its place and size
			      left, top: number - the place of the window, as fractions 0..1 of the messages
			        area (overlay only, default: a cascade, so two windows never land on each other)
			      width, height: number - the size of the window, as fractions 0..1 of the messages
			        area (overlay only, default: as large as the payload needs)
			      visible: boolean - show or hide the payload (default true; custom data: false)
			      temporary: boolean - do not persist the payload (default false)
			      replacement_key: string - replace the item already carrying this key;
			        re-appending the same handle under the same key changes nothing
			      Without a surface the payload is plain additional chat data and lands in the side
			      panel. An unknown key, an unknown value, a key of another surface or a placement
			      without its surface is an error, not a silent fallback. A surface on custom data is
			      an error too.

			  A window belongs to the user: it can be collapsed in place or hidden into the chat's
			  tray, and both survive the next append under the same replacement_key, together with the
			  place it was dragged to. I.e. updating a window never brings it back or moves it.
			  visible = false is something else: it removes the window entirely, the tray row with it,
			  until it is set back to true.

			  A tab is the user's too: opening one is a click, clicking the open tab again returns to
			  the conversation, and a replacement under the same key never closes it. Only one tab is
			  open at a time; opening another closes the previous one. visible = false takes the tab
			  off the strip and returns to the conversation, and true puts it back.

			  Returns: additional_data - the handle of the attached entry (see below).

			--- dass.chat.remove_data(key) -> boolean
			  Removes what the key names from the chat:
			    - a 1-based index (the position in the list list_data() returns at the moment of the call)
			    - a replacement_key string - every entry carrying it
			    - an additional_data handle - every placement of its payload
			    - the original attachable handle (uicontrol/terminal) - everything it attached
			  A removed payload is disposed: a live terminal goes away with its process.
			  Returns: boolean - true when something was removed.

			--- dass.chat.list_data() -> table
			  Returns a SNAPSHOT array of additional_data handles - the entries a script may own on
			  this chat, in collection order: parts, payloads of attachable handles and custom data.
			  Engine-internal data (prompt anchors, token cost, checkpoints, agent markers) is NOT
			  listed. The handles inside stay live.

			--- dass.chat.get_data(key) -> additional_data or nil
			  Looks up one entry of this chat by the same key remove_data() takes: a 1-based index
			  in the list list_data() returns, a replacement_key string, or a handle (an
			  additional_data handle or the uicontrol/terminal handle it came from).
			  Returns: additional_data or nil when the key matches nothing. An argument of another
			  type is an error.

			--- dass.chat.has_data(key) -> boolean
			  Whether get_data(key) would find an entry on this chat.

			--- dass.chat.input() -> chat_input_active
			  Returns the live handle of the chat's desktop input. It is NOT the WebUI input: the
			  WebUI keeps its own ephemeral input per participant and is unaffected.
			  chat_input_active follows the active buffer: every property and method resolves the
			  edit buffer while a message is being edited, otherwise the draft for a new message.
			  Use its draft/edit properties for a fixed buffer, and is_editing/editing_message to
			  see the current mode. See CHAT_INPUT HANDLE below.

			--- dass.chat.on_close(func) -> callback_registration
			  Registers func to run when this chat closes: closing the chat tab or shutting the application down.

			  Parameters:
			    - func: function - a plain function, called with no arguments. It cannot await: the
			      close path is synchronous, so a task started here outlives the chat.

			  Returns: chat_close_hook - the registration (see below).

			  Hooks run LIFO, the last registered first, at a point where the chat's services are
			  still alive. An exception in one hook is logged and the rest still run.

			CHAT_INPUT HANDLE ('chat_input' and 'chat_input_active'):

			  A chat_input handle is one input buffer of the chat (draft or edit). chat_input_active
			  is the handle returned by dass.chat.input(); it inherits every chat_input member and
			  resolves the buffer on every call.

			  Properties (chat_input, read/write):
				- content: string - the buffer text

			  Properties (chat_input_active, read-only):
				- draft: chat_input - the fixed handle over the new-message draft
				- edit: chat_input or nil - the fixed handle over the edit buffer; nil when no
				  message is being edited
				- is_editing: boolean - whether a message is being edited
				- editing_message: chat_message or nil - the message in the edit buffer

			  Methods (chat_input and chat_input_active):
				- input:append_part(spec) -> additional_data - the same spec table as
				  dass.chat.append_part(); 'content' reaches the model-facing content of the
				  message that will be sent
				- input:append_data(handle_or_value, [options]) -> additional_data
				- input:remove_data(key) -> boolean - the same key as dass.chat.remove_data()
				- input:list_data() -> table - the entries of this buffer as additional_data handles
				- input:get_data(key) -> additional_data or nil
				- input:has_data(key) -> boolean

			  Parts and custom values attached to the draft become additional data of the sent
			  message; those attached to the edit buffer become additional data of the replacement
			  message. A chat_input handle always stays on the buffer it names; only
			  chat_input_active follows the current mode (capture draft/edit explicitly when the
			  target must not change across awaits).

			MESSAGE HANDLE ('chat_message'):

			  Properties (read/write):
			    - content: string - the message text
			    - reasoning_signature: string or nil - the reasoning signature string (valid only for assistant messages)
			    - reasoning_content: string or nil - the reasoning message content (valid only for assistant messages)
			    - error: string or nil - the message error (locale-rendered on read)
			    - disabled_for_agents: boolean - hide the message from every agent

			  Properties (read-only):
			    - role: string - "user", "assistant", ...
			    - id: number - database message id (-1 if unsaved)
			    - index: number - index in the chat history (1-based)
			    - branch_index: number - selected branch index (1-based)
			    - branches_count: number - number of available branches
			    - is_user_like: boolean or nil - whether the assistant message pretends to be a user message
			    - usage: chat_message_usage or nil - usage statistics (see below)

			  Methods:
			    - msg:append_part(spec) -> additional_data - the same spec table as
			      dass.chat.append_part(); 'content' here reaches the model-facing content of
			      THIS message
			    - msg:append_data(handle_or_value, [options]) -> additional_data - append one
			      attachable handle (a 'uicontrol' or a live 'terminal') or one custom value.
			      Options are the same as for dass.chat.append_data(), except 'surface': surfaces
			      exist on the chat only
			    - msg:remove_data(key) -> boolean - the same key as dass.chat.remove_data()
			    - msg:list_data() -> table - the entries of this message as additional_data handles
			    - msg:get_data(key) -> additional_data or nil
			    - msg:has_data(key) -> boolean
			    - msg:tool_calls() -> table - a SNAPSHOT array of 'tool_call' handles in call order
			      (empty when the message made none). A tool call belongs to the message that
			      made it - an assistant message, or a user message that called a tool itself.
			      See print_namespace_manuals(dass.tool) for the 'tool_call' handle.

			  Parts created from Lua are never restored into the input draft when the message is
			  edited: there is no draft state that produced them.

			ADDITIONAL_DATA HANDLE ('additional_data'):

			  A handle over one entry of a host's additional data - the chat, a message, a tool
			  call or an input buffer. Returned by append_part(), append_data() and the data lookups. The handle is a
			  live view: its properties read and write the attached entry itself, so the UI and the
			  database see the change at once. Two handles are equal when they wrap the same entry.

			  A property that does not apply to the entry's kind reads nil, and writing it raises an
			  error naming the kind. Writing to an entry that has already left its host (the user
			  closed its tab, a replacement_key replaced it) raises too, while reads keep returning
			  the last state; remove() then returns false.

			  Properties (read-only):
			    - kind: string - "part", "uicontrol", "terminal" or "value"
			    - surface: string or nil - "rail", "overlay", "tab" or "header"; nil for a bare
			      entry or a part

			  Properties (read/write):
			    - visible: boolean - effective visibility (envelope and payload); a write sets both
			    - temporary: boolean - not persisted into the database when true
			    - replacement_key: string or nil - the key this entry is replaced by; kept on the
			      envelope and its payload alike
			    - title: string or nil - a part, an overlay window or a tab
			    - icon: string or nil - an icon name from icon.list() (a part, an overlay, a tab)
			    - closeable: boolean - an overlay window or a tab: the user may close it
			    - state: string or nil - an overlay window: "normal", "collapsed" or "hidden"
			    - left, top, width, height: number or nil - an overlay window, fractions 0..1 of
			      the messages area; width/height nil hugs the content
			    - horizontal, vertical: string - an input-rail entry: "left"/"right", "top"/"bottom"
			    - color: string or nil - a part's accent color as a hex string, e.g. "#ff88cc"
			    - content: string or nil - a content part's model-facing text
			    - attachment: image or nil - a native-attachment part's image
			    - payload: uicontrol, terminal or any - the live payload behind the entry: the
				  uicontrol handle for a "uicontrol" item, the terminal handle for a "terminal" item,
				  or the decoded value (a copy) for a "value" item; nil for a part. A write replaces
				  the stored value of a "value" item and is refused for the other kinds - change a
				  uicontrol or a terminal through the handle itself (set_axaml, write, ...)

			  Methods:
			    - item:remove() -> boolean - detach every placement of this entry's payload from
			      the host, disposing it (a live terminal goes away with its process). false when
			      the entry had already left its host.
			    - item:size_to_content() - an overlay window: drop its explicit size, so it hugs
			      its payload again

			  Kinds:
			    - "part" - a chip from append_part()
			    - "uicontrol" - the payload of a dass.ui.create_control() handle
			    - "terminal" - the payload of a process.run_terminal() handle
			    - "value" - custom data appended as a table or value: an additional-data entry of
				  this host, not a key-value store

			  An entry placed on a surface is an envelope around the payload: kind reports the
			  payload, surface reports the envelope. One payload may be attached several times; every
			  placement is its own entry, while removing any of them removes the payload and all its
			  placements together.

			  CUSTOM DATA vs store.*: the "value" kind is NOT a replacement for store.chat or
			  store.session. A script's own state belongs in store.* - a private key-value map that
			  nobody else lists or removes. A custom value exists for data that BELONGS to a host
			  item (the chat, a message or a tool call): it sits next to that item's chips and
			  windows, other scripts and the data API can list it, find it by replacement_key or
			  handle and remove it, it carries visible/temporary/replacement_key metadata, and it
			  lives and dies with the host item (a message's or a tool call's value goes away with
			  it, while store.chat is always chat-wide).

			MESSAGE USAGE HANDLE ('chat_message_usage'):

			  Properties (read-only):
			    - model_name: string - the model that produced the message
			    - input_tokens: number or nil - tokens sent to the model as input
			    - cache_create_tokens: number or nil - input tokens written to the prompt cache
			    - input_cache_hit_tokens: number or nil - input tokens served from the prompt cache
			    - input_cache_miss_tokens: number or nil - input tokens that missed the prompt cache
			    - output_tokens: number or nil - tokens generated by the model
			    - time_to_first_token: number - seconds until the first output token arrived
			    - generation_time: number - seconds spent generating the message

			CALLBACK REGISTRATION ('callback_registration'):

			  Properties (read-only):
			    - registered: boolean - true while the registration will still run

			  Methods:
			    - h:cancel() -> boolean - unregisters it; true when it was still registered

			NOTES:
			  - The hook runs detached from the cancellation of the call that registered it: a Stop
			    later does not skip it, and a hook cannot cancel the chat close.
			  - A process kill runs nothing. This is a courtesy, not a guarantee.
			  - Scripts reload without closing the chat and a hook survives that reload, so
			    registering unconditionally whenever a script loads makes it run twice. Register from
			    a tool or a command (one call, one hook), or keep a flag in store.session.

			EXAMPLES:

			  local messages = dass.chat.get_messages()
			  local last = messages[#messages]
			  print(last.role, last.content)
			  last:append_part{ title = "handled", icon = "Star", color = "#ff88cc" }

			  -- A chip that is also a text contribution, replaced in place while a job runs.
			  local chip = msg:append_part{ title = "Step 1/3", icon = "Download",
			      content = "Reading files...", replacement_key = "job" }
			  msg:append_part{ title = "Step 2/3", icon = "Download", content = "Writing...",
			      replacement_key = "job" } -- the same chip, updated
			  chip:remove() -- nothing to remove any more: it was replaced

			  -- An image as a chip.
			  local image = image.load("shot.png")
			  msg:append_part{ attachment = image, title = "Screenshot" }

			  -- A live terminal can be attached to any host, including the chat.
			  local t = process.run_terminal("claude")
			  if t then dass.chat.append_data(t) end

			  -- A control on the input rail: the right group of the strip above the input.
			  local ui = dass.ui.create_control("...", model)
			  local item = dass.chat.append_data(ui, { surface = "rail", horizontal = "right", vertical = "top" })
			  print(item.kind, item.surface) -- "uicontrol" "rail"
			  item:remove() -- takes the rail item and the control with it

			  -- Custom data attached to a message: an entry other scripts can find by key.
			  -- (A script's own keyed state belongs in store.chat / store.session.)
			  msg:append_data({ step = 3, seen = { "a", "b" } }, { replacement_key = "progress" })
			  local state = msg:get_data("progress")
			  print(state.kind, state.payload.step) -- "value" 3
			  state.payload = { step = 4 }
			  for i, entry in ipairs(msg:list_data()) do
			    print(i, entry.kind, entry.surface)
			  end

			  -- Every tool call the message made, with its result.
			  for _, call in ipairs(msg:tool_calls()) do
			    print(call.name, call.status, call.success, call.content)
			    local args = json.decode_tolerant(call.arguments)
			    print(call.id, call.title, call.is_completed)
			  end

			  -- Something small and synchronous: a close hook cannot await
			  local hook = dass.chat.on_close(function()
			    -- remember: no awaits inside a hook!
			    -- it runs in a synchronous context where `await` keyword is not allowed
			    -- (same as addon-based Lua scripts (inside .agents/scripts/lua)).
			    fs.write(".llmassist/notes.md", table.concat(notes, "\n"))
			  end)

			  -- The player changed their mind
			  hook:cancel()
			""";

		private readonly Chat _chat;
		private readonly LuaDataAttachmentDispatcher _dispatcher;
		private readonly LuaChatClosingHandler _closingHandler;

		public LuaApiChat(Chat chat, LuaDataAttachmentDispatcher dispatcher,
			LuaChatClosingHandler closingHandler)
		{
			_chat = chat;
			_dispatcher = dispatcher;
			_closingHandler = closingHandler;
		}

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["get_messages"] = new LuaCallbackFunction(GetMessages);
			ns["get_title"] = new LuaCallbackFunction(GetTitle);
			ns["get_topic"] = new LuaCallbackFunction(GetTopic);
			ns["current_message"] = new LuaCallbackFunction(CurrentMessage);
			ns["append_part"] = new LuaCallbackFunction(AppendPart);
			ns["append_data"] = new LuaCallbackFunction(AppendData);
			ns["remove_data"] = new LuaCallbackFunction(RemoveData);
			ns["list_data"] = new LuaCallbackFunction(ListData);
			ns["get_data"] = new LuaCallbackFunction(GetData);
			ns["has_data"] = new LuaCallbackFunction(HasData);
			ns["input"] = new LuaCallbackFunction(Input);
			ns["on_close"] = new LuaCallbackFunction(OnClose);
			return null;
		}

		private LuaValue[] OnClose(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.chat.on_close", "func");
			var function = args.Require<LuaFunction>(0);
			return [LuaCallbackRegistration.Wrap(_closingHandler.Register(function, ctx))];
		}

		private LuaValue[] GetMessages(LuaCallingContext ctx, LuaValue[] args)
		{
			var table = new LuaTable();
			var index = 1;
			foreach (var message in _chat.Messages)
				table.Set(index++, LuaChatMessage.Wrap(message, _dispatcher));
			return [table];
		}

		private LuaValue[] Input(LuaCallingContext ctx, LuaValue[] args)
			=> [LuaChatInputActive.Wrap(_chat, _dispatcher)];

		private LuaValue[] GetTitle(LuaCallingContext ctx, LuaValue[] args)
			=> [new LuaValue(_chat.Title)];

		private LuaValue[] GetTopic(LuaCallingContext ctx, LuaValue[] args)
			=> [new LuaValue(_chat.Topic)];

		private LuaValue[] CurrentMessage(LuaCallingContext ctx, LuaValue[] args)
		{
			LuaValue message = LuaExecutionContext.Message is { } current
				? LuaChatMessage.Wrap(current, _dispatcher)
				: LuaValue.Nil;

			return [message];
		}

		private LuaValue[] AppendPart(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.chat.append_part", "spec");
			return [LuaAdditionalDataAppender.AppendPart(_chat, args[0], "dass.chat.append_part(spec)")];
		}

		private LuaValue[] AppendData(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			const string call = "dass.chat.append_data(handle_or_value, options)";

			var args = new LuaApiArgs(rawArgs, "dass.chat.append_data", "handle_or_value", "[options]");
			return [LuaAdditionalDataAppender.AppendData(_chat, _dispatcher, args[0], args[1],
				LuaAttachmentHostKind.Chat, call)];
		}

		private LuaValue[] RemoveData(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.chat.remove_data", "key");
			var removed = LuaAttachmentListing.Remove(_chat, _dispatcher, args[0], "dass.chat.remove_data(key)");
			return [removed ? LuaValue.True : LuaValue.False];
		}

		private LuaValue[] ListData(LuaCallingContext ctx, LuaValue[] args)
		{
			var table = new LuaTable();
			var index = 1;
			foreach (var entry in LuaAttachmentListing.Collect(_chat))
				table.Set(index++, LuaAdditionalData.Wrap(_chat, entry));

			return [table];
		}

		private LuaValue[] GetData(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.chat.get_data", "key");
			var entry = LuaAttachmentListing.Find(_chat, _dispatcher, args[0], "dass.chat.get_data(key)");
			return [entry is null ? LuaValue.Nil : LuaAdditionalData.Wrap(_chat, entry)];
		}

		private LuaValue[] HasData(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.chat.has_data", "key");
			var found = LuaAttachmentListing.Find(_chat, _dispatcher, args[0], "dass.chat.has_data(key)") is not null;
			return [found ? LuaValue.True : LuaValue.False];
		}
	}
}
