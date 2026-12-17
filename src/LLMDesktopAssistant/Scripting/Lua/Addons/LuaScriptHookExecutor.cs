using AsyncLua.Values;
using LLMDesktopAssistant.Hooks;
using LLMDesktopAssistant.StructuredValues;
using LLMDesktopAssistant.StructuredValues.Converters;
using Serilog;

namespace LLMDesktopAssistant.Scripting.Lua.Addons
{
	public class LuaScriptHookExecutor : IHookExecutor
	{
		/// <inheritdoc/>
		public async Task<HookExecutionResult> ExecuteAsync(IServiceProvider services, HookInfo hook, INodeValue? payload,
			INodeValue? previous, string hookType, string? hookTarget, CancellationToken cancellationToken = default)
		{
			var luaService = services.GetRequiredService<LuaService>();

			var parameters = hook.ResolveParams();

			var luaPayload = hook.InputMode is ScriptInputMode.Json
				? new LuaValue(payload.ToJsonNode()?.ToJsonString() ?? "null")
				: payload.ToLuaValue();
			var luaPrevious = hook.InputMode is ScriptInputMode.Json
				? new LuaValue(previous.ToJsonNode()?.ToJsonString() ?? "null")
				: previous.ToLuaValue();

			LuaValue[] scriptResult;
			try
			{
				scriptResult = await luaService.ExecuteAsync(hook.Body, _ => { }, globals =>
				{
					globals["payload"] = luaPayload;
					globals["previous"] = luaPrevious;
					globals["hook_type"] = new LuaValue(hookType);
					globals["hook_target"] = string.IsNullOrEmpty(hookTarget) ? LuaValue.Nil : new LuaValue(hookTarget);

					if (parameters is not null)
					{
						globals["params"] = hook.InputMode is ScriptInputMode.Json
							? new LuaValue(parameters.ToJsonNode()?.ToJsonString() ?? "null")
							: parameters.ToLuaValue();
					}
				}, cancellationToken);
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex)
			{
				Log.Debug(ex, "Error executing Lua script hook {HookName} of type {HookType} on target {HookTarget}: {Error}",
					hook.Name, hookType, hookTarget, ex.Message);
				return new HookExecutionResult(null, null);
			}

			return scriptResult.ToHookResult(hookType, hookTarget);
		}
	}
}
