using System.ComponentModel;
using System.IO;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Settings;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Scripting.Lua;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Executors;
using LLMDesktopAssistant.Tools.Execution.Support;
using LLMDesktopAssistant.Utils;
using Material.Icons;

namespace LLMDesktopAssistant.Tools.Implementations.Scripting
{
	[ToolModule]
	public class LuaInterpreterToolModule : ToolModule
	{
		private readonly LuaService _lua;
		private readonly IWorkingDirectoryAccessService _wdAccess;

		public LuaInterpreterToolModule(LuaService lua, IWorkingDirectoryAccessService wdAccess)
		{
			_lua = lua;
			_wdAccess = wdAccess;

			AddTool(new ToolInitializationInfo
			{
				Executor = Execute,
				StreamingAnalyzer = AnalyzeLua,
				Recomputer = AnalyzeLua,
				// A Lua run can reach the filesystem through the script API, so it excludes every file claim.
				StaticSyncKeys = [new(ToolSyncKeyKind.AllFiles, string.Empty, ToolSyncAccess.Write)],
				Icon = MaterialIconKind.LanguageLua,
				Name = "lua-execute",
				Description = $"""
					# MAIN INFO
					Lua is executing using AsyncLua {typeof(LuaState).Assembly.GetName().Version?.ToString() ?? ""}.
					Executes Lua and returns the script result along with messages printed by 'print' function
					(the `dass.tool.current_call():write(...)` works in a similar way).
					Lua has the API to interact with the application (called dASS).
					The `lua` argument is the script itself or a path to a *.lua or *.alua file.

					# AsyncLua changes
					You can use `async/await` in your scripts, for example:
					local async function doWork()
						await task.delay(100)
						return 'done'
					end
					print(await doWork())
					For full AsyncLua manuals call `addon-info` with the name `asynclua`

					# SMART UX WITH STREAMING AND STATUS ICONS/TITLES
					You can also use the current `tool_call` handle (`dass.tool.current_call()`) for streaming output,
					progress and status (for meta-tools and long-running scripts):

					-- 1. Basic streaming output with status icon (from Material Icons)
					local call = dass.tool.current_call()
					call.status_icon = "Download" -- "Download" is the icon name
					call.status_title = "Processing..." -- shown next to the tool name
					call:write("Step 1: Starting...")
					time.sleep(100)
					call:write("Step 2: Working...")
					time.sleep(100)
					call:write("Step 3: Done!")
					call:complete(true)

					-- 2. Progress bar and Markdown output
					call.use_markdown = true
					call.status_icon = "ChartTimeline"
					call.status_title = "Processing..."
					call.progress_min = 0 -- progress range, default 0..1
					call.progress_max = 10
					for i = 1, 10 do
					  call.progress = i
					  call:write(string.format("  - **Item %d** completed", i))
					  time.sleep(100) -- simulate work
					end
					call.progress = 1.0
					call.status_icon = "Check"
					call.status_title = "All done!"
					call:complete(true)

					-- 3. Structured result + error handling
					local ok, data = pcall(fs.read, "data.json")
					if not ok then
					  call.status_icon = "AlertCircle"
					  call.status_title = "File not found"
					  call:write("Error: " .. data)
					  call:complete(false)
					  return
					end
					local parsed = json.decode(data)
					call.structured = parsed
					call.status_icon = "FileCheck"
					call.status_title = "Loaded"
					call:complete(true)
					
					# SEE MANUALS BEFORE USING THE API
					Use `addon-info(*script name*)` tool to get information about specific script (native API or custom).
					To get list of all available scripts, use `addon-list_available(kinds: ["scripts/lua"])` tool.
					""",
				NameKey = Locale.GetKey("tool.name.lua-execute"),
				DescriptionKey = Locale.GetKey("tool.description.lua-execute"),
				CategoryKey = Locale.GetConstKey("Lua"),
				CategoryIcon = MaterialIconKind.ScriptTextOutline,
				DefaultExpectedBehaviour = ToolBehaviour.PossiblyUnexpected
			});
		}

		private static object? AnalyzeLua(ToolMethodCapability capability, IToolExecutionContext ctx,
			string? lua = null, string? callTitle = null)
		{
			var streaming = capability == ToolMethodCapability.Streaming;

			var truncated = ScriptPreview.Update(ctx, lua,
				ScriptPreview.LanguageFor(lua, "lua", ".lua", ".alua"), null, streaming);

			ctx.Call.SetStatusTitle(ScriptToolStatus.Compose(callTitle, lua, streaming));

			if (streaming)
				return truncated ? StreamingToolAnalysisResult.Stop : StreamingToolAnalysisResult.Continue;

			ctx.Call.ExpectedBehaviour = ctx.DeclaredBehaviour;
			return null;
		}

		private async Task<ToolExecutionResult> Execute(
			[Description(ToolArgumentDescriptions.CallTitle)] string callTitle,
			[Description("The Lua code to execute, or a path to a *.lua or *.alua file.")]
			[MainArgument] string lua,
			IToolExecutionContext ctx,
			bool isolatedExecution = true,
			CancellationToken cancellationToken = default)
		{
			ctx.Call.SetStatusTitle(ScriptToolStatus.Compose(callTitle, lua, streaming: false));

			try
			{
				var source = ScriptPreview.IsPath(lua, ".lua", ".alua")
					? File.ReadAllText(_wdAccess.AccessPath(lua, DirectoryAccessMode.Execute))
					: lua;

				LuaValue[] scriptResult;
				if (isolatedExecution)
				{
					// A fresh clone of the global environment: mutations do not leak into the persistent state.
					scriptResult = await _lua.ExecuteAsync(source, print => ctx.Call.AppendResultLine(print), _ => { }, cancellationToken);
				}
				else
				{
					// The shared, persistent Lua state (registered scripts and accumulated state are visible).
					scriptResult = await _lua.ExecuteAsync(source, print => ctx.Call.AppendResultLine(print), null, cancellationToken);
				}

				if (scriptResult.Length > 0)
					ctx.Call.AppendResultLine("Script returned: " + string.Join(", ", scriptResult.Select(r => r.ToString())));
				LuaScriptToolVerdict.Record(ctx.Call, true);
			}
			catch (LuaRuntimeException srex)
			{
				ctx.Call.AppendResultLine("Caught error: " + (DebugHelper.IsDebug ? srex.ToString() : srex.Message));
				ctx.Call.AppendResultLine("Remember to read the manuals for API");
				LuaScriptToolVerdict.Record(ctx.Call, false);
			}
			catch (Exception ex)
			{
				ctx.Call.AppendResultLine("Caught error: " + (DebugHelper.IsDebug ? ex.ToString() : ex.Message));
				ctx.Call.AppendResultLine("Remember to read the manuals for API");
				LuaScriptToolVerdict.Record(ctx.Call, false);
			}

			return LuaScriptToolVerdict.Succeeded(ctx.Call) ? ToolExecutionResult.Succeeded : ToolExecutionResult.Failed;
		}
	}
}
