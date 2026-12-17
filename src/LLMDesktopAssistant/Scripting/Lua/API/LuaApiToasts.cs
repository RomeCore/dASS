using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Services.Instances;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for showing toast notifications in the UI: <c>dass.toast.*</c>.
	/// Thin wrapper over <see cref="IToastService"/>.
	/// </summary>
	[LuaApi(chatScoped: false)]
	public class LuaApiToasts : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "dass-toast";

		/// <inheritdoc/>
		public override string Description => "Shows info, warning, error and success toasts in the application UI through dass.toast.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.dass-toast");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.dass-toast.description");

		/// <inheritdoc />
		public override string? Namespace => "dass.toast";

		/// <inheritdoc />
		public override string? Manuals => """
			--- dass.toast - toast notification API

			Shows toast notifications (popup messages) in the application UI.

			FUNCTIONS:

			--- dass.toast.info(title, [description], [durationSeconds])
			  Shows an informational toast.
			  Parameters:
			    - title: string - toast title (supports Markdown)
			    - description: string (optional) - additional text
			    - durationSeconds: number (optional, default 5) - auto-dismiss seconds
			  Returns: nil

			--- dass.toast.warning(title, [description], [durationSeconds])
			  Shows a warning toast (default duration: 6 seconds).

			--- dass.toast.error(title, [description], [durationSeconds])
			  Shows an error toast (default duration: 8 seconds).

			--- dass.toast.success(title, [description], [durationSeconds])
			  Shows a success toast (default duration: 5 seconds).

			EXAMPLES:

			  dass.toast.info("File saved!")
			  dass.toast.warning("Disk almost full", "Only 500 MB remaining", 10)
			  dass.toast.error("Connection lost", "Check your network settings")
			  dass.toast.success("**Build complete**", "All 42 tests passed")
			""";

		private readonly IToastService _toastService;

		public LuaApiToasts(IToastService toastService)
		{
			_toastService = toastService;
		}

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["info"] = new LuaCallbackFunction(Info);
			ns["warning"] = new LuaCallbackFunction(Warning);
			ns["error"] = new LuaCallbackFunction(Error);
			ns["success"] = new LuaCallbackFunction(Success);
			return null;
		}

		private LuaValue[] Info(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.toast.info", "title", "[description]", "[durationSeconds]");
			_toastService.ShowInfo(
				args.Require<string>(0),
				args.Optional<string>(1),
				args.Optional(2, 5.0));
			return [LuaValue.Nil];
		}

		private LuaValue[] Warning(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.toast.warning", "title", "[description]", "[durationSeconds]");
			_toastService.ShowWarning(
				args.Require<string>(0),
				args.Optional<string>(1),
				args.Optional(2, 6.0));
			return [LuaValue.Nil];
		}

		private LuaValue[] Error(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.toast.error", "title", "[description]", "[durationSeconds]");
			_toastService.ShowError(
				args.Require<string>(0),
				args.Optional<string>(1),
				args.Optional(2, 8.0));
			return [LuaValue.Nil];
		}

		private LuaValue[] Success(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.toast.success", "title", "[description]", "[durationSeconds]");
			_toastService.ShowSuccess(
				args.Require<string>(0),
				args.Optional<string>(1),
				args.Optional(2, 5.0));
			return [LuaValue.Nil];
		}
	}
}
