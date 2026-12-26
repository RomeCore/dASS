using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.StructuredValues.Converters;
using LLMDesktopAssistant.Tools;
using LLMDesktopAssistant.Tools.Execution.Calls;
using LLMDesktopAssistant.Tools.Execution.Contexts;
using LLMDesktopAssistant.Tools.Execution.Dispatch;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Sinks;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	[LuaApi(chatScoped: true)]
	public class LuaApiTools : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "dass-tool";

		/// <inheritdoc/>
		public override string Description => "Calls and lists the registered assistant tools from Lua through dass.tool.call and dass.tool.list, and hands out the running call through dass.tool.current_call.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.dass-tool");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.dass-tool.description");

		/// <inheritdoc />
		public override string? Namespace => "dass.tool";

		/// <inheritdoc />
		public override string? Manuals => """
			--- dass.tool - assistant's tool system

			Provides access to all registered tools (filesystem, web search, Python
			execution, etc.) directly from Lua scripts.

			FUNCTIONS:

			--- dass.tool.current_call() -> tool_call or nil
			  Returns the 'tool_call' handle of the tool call the script is running inside, or nil when
			  the script runs outside a tool call (a prompt-context script, a chat-level command, ...).
			  The handle is live: its properties and methods write straight into the running call, so
			  the card and the prompt see the change at once.

			  Returns: tool_call or nil - see the 'tool_call' manual (print_namespace_manuals(dass.tool)).

			--- async dass.tool.call(name, args) -> tool_call
			  Calls a registered tool by name and returns the 'tool_call' handle of the invocation.

			  Parameters:
				- name: string - tool name (e.g. "web-search", "fs-read_entry")
				- args: table - arguments to pass to the tool, converted to JSON internally.
				  Use string keys matching the tool's argument schema.
				  Booleans: true / false
				  Arrays: { "a", "b", "c" }
				  Nested objects: { key = { subkey = "value" } }
				  If the tool requires no arguments, pass an empty table {}.

			  Returns: tool_call - the handle of the call: read `content`, `success` and `structured`
			  from it (the call is nested: in-memory only, with no card of its own).

			  A tool-level failure is not an exception: check `success` and `content`. An error is
			  thrown only when the tool name is not registered. A nested call is a script invocation:
			  it skips policy and confirmation (the script is trusted) and it never asks the user.

			--- dass.tool.list()
			  Returns a table with detailed information about all registered tools.

			  Returns: table - array of tool info tables. Each entry contains:
			    - name: string - tool name (e.g. "web-search")
				- description: string - tool description, the text the model reads
				- category: string - localized category text (e.g. "web", "scripting")
				- category_key: string - the localized key behind the category
				- display_name: string - localized user-friendly name
				- display_name_key: string - the localized key behind the display name
				- display_description: string - localized description for the user interface
				- display_description_key: string - the localized key behind the display description
			    - enabled: boolean or nil - whether the tool is enabled, nil when tool is not changed by settings and default 'enabled' state is used
			    - approval_level: string - the tool's approval policy, in kebab-case. One of:
			        "default" - tool is subject to the agent's default approval level
			        "policy-based" - defer to the agent's behaviour policy (auto-approve, prompt, or reject)
			        "policy-ask-or-disallow" - prompt the user even if the agent auto-approved the behaviour
			        "policy-approve-or-ask" - never disallow; auto-approve or prompt per agent policy
			        "policy-auto-approve-unless-disallowed" - never prompt; execute unless explicitly disallowed
			        "policy-auto-disallow-unless-approved" - never prompt; reject unless explicitly auto-approved
			        "always-approve" - execute immediately, bypassing all policy checks
			        "always-ask" - always prompt the user for confirmation
			        "always-disallow" - always reject without executing
			    - source: string - tool source ("native", "meta", "mcp")
			    - arguments: table - JSON schema of the arguments

			EXAMPLES:

			  -- Flip a coin (structured result)
			  local r = await dass.tool.call("random-coin_flip", {})
			  print("Success:", r.success)
			  print("Result:", r.content)

			  -- The call this script is running in
			  local call = dass.tool.current_call()
			  if call then call:write("step done") end

			  -- Search the web
			  local r = await dass.tool.call("web-search", {
			    query = "weather in London",
			    maxResults = 3
			  })
			  if r.success then
			    print(r.content)
			  end

			  -- Read a file
			  local r = await dass.tool.call("fs-read_entry", {
			    path = "README.md"
			  })
			  print(r.content)

			NOTES:
			- Lua tables are automatically serialized to JSON.
			- Table keys must be strings (quotes optional in Lua,
			  but use ["key-name"] for keys containing spaces or hyphens).
			- The result is a structured table containing content, success status, and metadata.
			""";

		private readonly Chat _chat;
		private readonly IAddonSetCollector<ToolInfo> _toolsetCollector;
		private readonly IToolInvocationDispatcher _dispatcher;
		private readonly LuaDataAttachmentDispatcher _attachmentDispatcher;

		/// <summary>
		/// A nested call has no owning chat message, so the script entry passes its own context factory
		/// instead of the chat tool's stamped one.
		/// </summary>
		private readonly IToolExecutionContextFactory _contextFactory;

		public LuaApiTools(Chat chat, IAddonSetCollector<ToolInfo> toolsetCollector,
			IToolInvocationDispatcher dispatcher, LuaDataAttachmentDispatcher attachmentDispatcher)
		{
			_chat = chat;
			_toolsetCollector = toolsetCollector;
			_dispatcher = dispatcher;
			_attachmentDispatcher = attachmentDispatcher;
			_contextFactory = new ScriptToolContextFactory(_chat);
		}

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["call"] = new LuaCallbackFunction(Call);
			ns["list"] = new LuaCallbackFunction(ListTools);
			ns["current_call"] = new LuaCallbackFunction(CurrentCall);
			return null;
		}

		private LuaValue[] CurrentCall(LuaCallingContext ctx, LuaValue[] args)
		{
			LuaValue call = LuaExecutionContext.Tool is { } tool
				? LuaToolCall.Wrap(tool.Call, _attachmentDispatcher)
				: LuaValue.Nil;

			return [call];
		}

		public async Task<LuaValue[]> Call(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.tool.call", "name", "[args]");
			var functionName = args.Require<string>(0);

			var tool = _toolsetCollector.GetAvailableAddons().GetByName(functionName)
				?? throw new LuaRuntimeException($"Tool '{functionName}' not found.");

			// The call is in-memory and belongs to the script, not to the tool the script is running in.
			var call = new ScriptToolCall
			{
				ToolName = tool.Name,
				Arguments = args.Has(1)
					? args[1].ToConstNodeValue(tolerant: true).ToJsonNode()?.ToJsonString() ?? "{}"
					: "{}"
			};

			await _dispatcher.RunAsync(new ToolInvocationRequest
			{
				Source = ToolInvocationSource.Script,
				Call = call,
				Descriptor = tool,
				Confirmation = ConstantConfirmationSink.Approve,
				ContextFactory = _contextFactory,
				// A nested call is programmatic: there is no surface to render a form on and nobody to
				// answer it. UI-requiring tools must take their non-interactive path instead of hanging.
				RunningInUi = false
			}, ctx.CancellationToken);

			return [LuaToolCall.Wrap(call, _attachmentDispatcher)];
		}

		public LuaValue[] ListTools(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var resultTable = new LuaTable();

			int i = 1;
			foreach (var tool in _toolsetCollector.GetAvailableAddons())
			{
				var entry = ToolToTable(tool);
				resultTable.Set(i++, entry);
			}

			return [resultTable];
		}

		private static LuaTable ToolToTable(ToolInfo tool)
		{
			var result = new LuaTable();
			result["name"] = new LuaValue(tool.Name);
			result["description"] = new LuaValue(tool.Description);
			result["category"] = new LuaValue(tool.CategoryKey?.Value ?? string.Empty);
			result["category_key"] = new LuaValue(tool.CategoryKey?.Key ?? string.Empty);
			result["display_name"] = new LuaValue(tool.NameKey.Value);
			result["display_name_key"] = new LuaValue(tool.NameKey.Key);
			result["display_description"] = new LuaValue(tool.DescriptionKey.Value);
			result["display_description_key"] = new LuaValue(tool.DescriptionKey.Key);
			result["enabled"] = tool.Enabled is null ? LuaValue.Nil : LuaValue.FromBoolean(tool.Enabled.Value);
			result["approval_level"] = tool.ApprovalLevel is null ? new LuaValue("default") :
				new LuaValue(KebabEnumNames<ToolApprovalLevel>.Serialize(tool.ApprovalLevel.Value) ?? "policy-based");
			result["source"] = new LuaValue(tool.ToolSource.ToString().ToLower());
			result["arguments"] = tool.ArgumentSchema.ToConstNodeValue().ToLuaValue();
			return result;
		}
	}
}
