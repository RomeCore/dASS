using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.StructuredValues.Converters;
using LLMDesktopAssistant.Tools;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Executors;
using LLMDesktopAssistant.Tools.Execution.Support;
using LLMDesktopAssistant.Tools.Scripting;
using RCLargeLanguageModels.Tools;

namespace LLMDesktopAssistant.Scripting.Lua.Addons
{
	/// <summary>
	/// Lua implementation of <see cref="IScriptableToolEngine"/>.
	/// Handles tools written in Lua with YAML frontmatter in `--[[ ... ]]` blocks.
	/// </summary>
	[Service(typeof(IScriptableToolEngine))]
	public class LuaToolEngine : IScriptableToolEngine
	{
		public IReadOnlyList<IScriptEngineDescriptor> Descriptors { get; } = [LuaScriptEngineDescriptor.Instance];

		public IToolMainExecutor CreateExecutor(ToolInfo tool)
		{
			return new DelegateMainExecutor(async (args, ctx, cancellationToken) =>
			{
				try
				{
					var luaService = ctx.Services.GetRequiredService<LuaService>();

					// The descriptor is the per-chat clone (it carries the change); the captured addon is the
					// parse-time original, whose Change is always null.
					var effectiveTool = ctx.Descriptor as ToolInfo ?? tool;
					var parameters = effectiveTool.ResolveParams();

					var scriptResult = await luaService.ExecuteAsync(tool.Body, print => ctx.Call.AppendResultLine(print), g =>
					{
						// json-input: true hands the arguments over as JSON text the body decodes itself; auto and
						// false keep the native table, which is what a Lua script usually wants.
						g["tool_args"] = effectiveTool.InputMode is ScriptInputMode.Json
							? new LuaValue(args?.ToJsonString() ?? "null")
							: args.ToConstNodeValue().ToLuaValue();

						if (parameters is not null)
						{
							g["params"] = effectiveTool.InputMode is ScriptInputMode.Json
								? new LuaValue(parameters.ToJsonNode()?.ToJsonString() ?? "null")
								: parameters.ToLuaValue();
						}
					}, cancellationToken);
					if (ctx.Call.StructuredResult is null)
					{
						var returned = scriptResult.Length > 0 ? scriptResult[0] : LuaValue.Nil;
						ctx.Call.SetStructuredResult(returned.ToConstNodeValue(tolerant: true).ToJsonNode());
					}
					ctx.Call.AppendResultLine("Script returned: " + string.Join(", ", scriptResult.Select(v => v.ToString())));
					LuaScriptToolVerdict.Record(ctx.Call, success: true);
				}
				catch (LuaRuntimeException srex)
				{
					ctx.Call.AppendResultLine("Caught error: " + srex.Message);
					LuaScriptToolVerdict.Record(ctx.Call, success: false);
				}
				catch (Exception ex)
				{
					ctx.Call.AppendResultLine("Caught error: " + ex.Message);
					LuaScriptToolVerdict.Record(ctx.Call, success: false);
				}

				return LuaScriptToolVerdict.Succeeded(ctx.Call) ? ToolExecutionResult.Succeeded : ToolExecutionResult.Failed;
			});
		}
	}
}
