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
					(the `dass.tool.result.write` works in a similar way).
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
					You can also use the `dass.tool.result` for streaming output, progress and status
					(for meta-tools and long-running scripts):
			
					-- 1. Basic streaming output with status icon (from Material Icons)
					dass.tool.result.set_status("Download", "Processing...") -- "Download" is the icon name, "Processing..." is the title
					dass.tool.result.write("Step 1: Starting...")
					time.sleep(100)
					dass.tool.result.write("Step 2: Working...")
					time.sleep(100)
					dass.tool.result.write("Step 3: Done!")
					dass.tool.result.complete_with_success()

					-- 2. Progress bar and Markdown output
					dass.tool.result.use_markdown(true)
					dass.tool.result.set_status("ChartTimeline", "Processing...")
					dass.tool.result.set_progress(0, 0, 10) -- current, min, max
					for i = 1, 10 do
					  dass.tool.result.set_progress(i)
					  dass.tool.result.write(string.format("  - **Item %d** completed", i))
					  time.sleep(100) -- simulate work
					end
					dass.tool.result.set_progress(1.0)
					dass.tool.result.set_status("Check", "All done!")
					dass.tool.result.complete_with_success()

					-- 3. Structured result + error handling
					local ok, data = pcall(fs.read, "data.json")
					if not ok then
					  dass.tool.result.set_status("AlertCircle", "File not found")
					  dass.tool.result.write("Error: " .. data)
					  dass.tool.result.complete_with_error()
					  return
					end
					local parsed = json.decode(data)
					dass.tool.result.set_structured(parsed)
					dass.tool.result.set_status("FileCheck", "Loaded")
					dass.tool.result.complete_with_success()
					
					# SEE MANUALS BEFORE USING THE API
					Use `addon-info(*script name*)` tool to get information about specific script (native API or custom).
					To get list of all available scripts, use `addon-list_available(kinds: ["scripts/lua"])` tool.
					""",
				NameKey = Locale.GetKey("tool.name.lua-execute"),
				DescriptionKey = Locale.GetKey("tool.description.lua-execute"),
				CategoryKey = Locale.GetConstKey("Lua"),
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

			var result = LuaExecutionContext.ToolResult;
			if (result is null)
				LuaExecutionContext.ToolResult = result = new LuaToolResult(ctx.Call);

			try
			{
				var source = ScriptPreview.IsPath(lua, ".lua", ".alua")
					? File.ReadAllText(_wdAccess.AccessPath(lua, DirectoryAccessMode.Execute))
					: lua;

				LuaValue[] scriptResult;
				if (isolatedExecution)
				{
					// A fresh clone of the global environment: mutations do not leak into the persistent state.
					scriptResult = await _lua.ExecuteAsync(source, print => result.Write(print), _ => { }, cancellationToken);
				}
				else
				{
					// The shared, persistent Lua state (registered scripts and accumulated state are visible).
					scriptResult = await _lua.ExecuteAsync(source, print => result.Write(print), null, cancellationToken);
				}

				if (scriptResult.Length > 0)
					result.Write("Script returned: " + string.Join(", ", scriptResult.Select(r => r.ToString())));
				result.Complete(true);
			}
			catch (LuaRuntimeException srex)
			{
				result.Write("Caught error: " + (DebugHelper.IsDebug ? srex.ToString() : srex.Message));
				result.Write("Remember to read the manuals for API");
				result.Complete(false);
			}
			catch (Exception ex)
			{
				result.Write("Caught error: " + (DebugHelper.IsDebug ? ex.ToString() : ex.Message));
				result.Write("Remember to read the manuals for API");
				result.Complete(false);
			}

			return result.ToExecutionResult();
		}
	}
}
