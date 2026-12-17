using System.Globalization;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;
using Serilog;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for the application language: <c>dass.locale.*</c>.
	/// Reads the current language, lists the codes that have translations, describes one code and resolves
	/// localized text from a .loc key or from an inline map of locale strings.
	/// </summary>
	/// <remarks>
	/// The language is an application setting, never a script decision: nothing here switches it. Callbacks
	/// registered with <c>on_changed</c> live as long as the chat - the platform does not unregister them,
	/// exactly like <c>dass.chat.on_close</c>, so a script that re-registers must cancel the old handle.
	/// </remarks>
	[LuaApi(chatScoped: true)]
	public class LuaApiLocale : LuaApiBase, ILuaCallbackOwner
	{
		/// <inheritdoc/>
		public override string Name => "dass-locale";

		/// <inheritdoc/>
		public override string Description => "The application language: the current code, the codes that have translations, detailed info per code and localized text from a .loc key or an inline map of locale strings.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.dass-locale");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.dass-locale.description");

		/// <inheritdoc/>
		public override string? Namespace => "dass.locale";

		/// <inheritdoc/>
		public override string? Manuals => """
			--- dass.locale - application language and localized text

			The language is global: every chat reads and shows the same one, and nothing here changes it.

			FUNCTIONS:

			--- dass.locale.language()
			  Returns: string - the current language code, "iv" for the invariant locale.
			  The value is read on every call, so a long-lived script sees a change.

			--- dass.locale.languages()
			  Returns: table - array of the language codes that have translations, "iv" first, the rest sorted.

			--- dass.locale.info(code)
			  Parameters:
			    - code: string - a language code, e.g. "ru-RU", "ru", "zh-Hans", "en-US", "fr-FR", "iv"
			  Returns: table or nil - nil when the code is neither a known culture nor a code with translations:
			    - code: string - the normalized code
			    - native_name: string - the language name in that language
			    - english_name: string - the language name in English
			    - available: boolean - there are translations for this code

			--- dass.locale.get(what, ...)
			  Resolves one localized string.
			  Parameters:
			    - what: string - a key looked up in the .loc files, e.g. "my-tool.greeting".
			      The keys of the application itself (common.*, settings.*, ...) are readable too, but they
			      are not an API: any of them may be renamed between versions.
			    - what: table - an inline map of locale code to text, no .loc file needed:
			        { "Invariant text", ["ru-RU"] = "Русский текст", ["en-US"] = "English text" }
			      The first element is the invariant entry, a string key is a language code. The lookup goes
			      exact code, then the language without its region ("ru" for "ru-RU"), then the invariant entry.
			    - ...: any - optional values substituted into the text with string.format placeholders,
			      that is {0}, {1} - not %s.
			  Returns: string or nil - nil when the key is missing, when the map has neither the language nor
			  an invariant entry, or when `what` is nil.

			--- dass.locale.on_changed(function)
			  Runs a function every time the language changes.
			  Parameters:
			    - function: function - called with the new code: callback("fr-FR")
			  Returns: callback_registration - call registration:Cancel() to stop it. Nothing is cancelled
			  automatically: the registration lives until the chat closes.

			EXAMPLES:

			  local code = dass.locale.language()                      -- "it-IT"
			  local title = dass.locale.get("my-tool.title") or "My tool"
			  local found = dass.locale.get({ "Found {0} files", ["ru-RU"] = "Найдено файлов: {0}", ["zh-Hans"] = "找到文件: {0}" }, count)

			  local registration = dass.locale.on_changed(function(code)
			    dass.toast.info("language: " .. code)
			  end)

			  -- later, when need to unsubscribe
			  registration:cancel()

			NOTES:

			  - Static text inside a dynamic AXAML control does not need this API at all: declare
			    xmlns:loc="using:LLMDesktopAssistant.Localization" and write Text="{loc:Loc 'my-tool.title'}";
			    the markup extension re-resolves itself when the language changes.
			  - get() returns a plain string, fixed at the moment of the call: a widget built from it stays in
			    the old language until the script sets the value again.
			  - Plural forms are not provided: write the keys you need, or pick the form in Lua.
			  - There is no number or date formatting here: that is dass.datetime.
			""";

		private readonly List<LuaCallbackRegistration> _subscriptions = [];
		private readonly Lock _lock = new();

		/// <summary>
		/// Initializes the API and starts listening for language changes.
		/// </summary>
		public LuaApiLocale()
		{
			LocalizationManager.StaticLanguageChanged += OnStaticLanguageChanged;
		}

		/// <inheritdoc/>
		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["language"] = new LuaCallbackFunction(Language);
			ns["languages"] = new LuaCallbackFunction(Languages);
			ns["info"] = new LuaCallbackFunction(Info);
			ns["get"] = new LuaCallbackFunction(Get);
			ns["on_changed"] = new LuaCallbackFunction(OnChanged);
			return null;
		}

		/// <summary>
		/// Registers a function to run on every language change.
		/// </summary>
		/// <param name="function">The function to run, called with the new language code.</param>
		/// <param name="context">The calling context the function was registered from.</param>
		/// <returns>The registration handle.</returns>
		public LuaCallbackRegistration Register(LuaFunction function, LuaCallingContext context)
		{
			var registration = new LuaCallbackRegistration(this, function, context);

			lock (_lock)
			{
				if (Disposed)
				{
					Log.Warning("dass.locale.on_changed(): the chat is closing, the callback will never run.");
					return registration;
				}

				_subscriptions.Add(registration);
			}

			return registration;
		}

		/// <inheritdoc/>
		public bool Contains(LuaCallbackRegistration registration)
		{
			lock (_lock)
				return _subscriptions.Contains(registration);
		}

		/// <inheritdoc/>
		public bool Unregister(LuaCallbackRegistration registration)
		{
			lock (_lock)
				return _subscriptions.Remove(registration);
		}

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				LocalizationManager.StaticLanguageChanged -= OnStaticLanguageChanged;

				lock (_lock)
					_subscriptions.Clear();
			}

			base.Dispose(disposing);
		}

		private static LuaValue[] Language(LuaCallingContext ctx, LuaValue[] args)
		{
			return [new LuaValue(LanguageCodes.ToDisplay(LocalizationManager.Current?.CurrentLanguage))];
		}

		private static LuaValue[] Languages(LuaCallingContext ctx, LuaValue[] args)
		{
			var result = new LuaTable();

			var codes = (LocalizationManager.Current?.GetAvailableLanguages() ?? [])
				.Select(LanguageCodes.ToDisplay)
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.OrderBy(code => code == LanguageCodes.Invariant ? 0 : 1)
				.ThenBy(code => code, StringComparer.Ordinal);

			foreach (var code in codes)
				result.Append(new LuaValue(code));

			return [result];
		}

		private static LuaValue[] Info(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.locale.info", "code");
			var requested = args.Require<string>(0);
			if (string.IsNullOrWhiteSpace(requested))
				throw args.Error("argument 1 (code) must be a non-empty string.");

			var code = LanguageCodes.Normalize(requested);
			var available = (LocalizationManager.Current?.GetAvailableLanguages() ?? [])
				.Any(candidate => string.Equals(LanguageCodes.Normalize(candidate), code, StringComparison.OrdinalIgnoreCase));

			CultureInfo? culture;
			if (code.Length == 0)
			{
				culture = CultureInfo.InvariantCulture;
			}
			else
			{
				try
				{
					culture = CultureInfo.GetCultureInfo(code);
				}
				catch (CultureNotFoundException)
				{
					// A .loc file may describe a code .NET does not know: it is still a language the app can show.
					culture = null;
				}
			}

			if (culture is null && !available)
				return [LuaValue.Nil];

			var info = new LuaTable();
			info.Set("code", code.Length == 0 ? LanguageCodes.Invariant : culture?.Name ?? code);
			info.Set("native_name", culture?.NativeName ?? requested);
			info.Set("english_name", culture?.EnglishName ?? requested);
			info.Set("available", LuaValue.FromBoolean(available));
			return [info];
		}

		private static LuaValue[] Get(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.locale.get", "what");
			if (args.Count == 0 || args[0].IsNil)
				return [LuaValue.Nil];

			string? text;
			if (args[0].Type == LuaType.String)
			{
				var key = args[0].AsStringUnsafe();
				text = string.IsNullOrEmpty(key) ? null : Locale.TryGet(key);
			}
			else if (args[0].Type == LuaType.Table)
				text = ResolveMap(args[0].AsTableUnsafe());
			else
				throw args.Error("argument 1 (what) must be a key string, a map of locale strings or nil.");

			if (text is null)
				return [LuaValue.Nil];

			if (args.Count > 1)
			{
				var formatArgs = new object?[args.Count - 1];
				for (int index = 1; index < args.Count; index++)
					formatArgs[index - 1] = args[index].IsNil ? null : args[index].ToClrObject<object>();

				text = string.Format(CultureInfo.CurrentCulture, text, formatArgs);
			}

			return [new LuaValue(text)];
		}

		private LuaValue[] OnChanged(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.locale.on_changed", "function");
			if (args[0].Type != LuaType.Function)
				throw args.Error("argument 1 (function) must be a function.");

			return [LuaCallbackRegistration.Wrap(Register(args[0].AsFunctionUnsafe(), ctx))];
		}

		/// <summary>
		/// Resolves an inline locale map: the first element is the invariant entry, string keys are locale codes.
		/// </summary>
		private static string? ResolveMap(LuaTable map)
		{
			var entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

			map.Get(1).TryToString(out var invariant);
			if (!string.IsNullOrEmpty(invariant))
				entries[string.Empty] = invariant;

			foreach (var key in map.Keys)
			{
				if (key.Type != LuaType.String)
					continue;

				var code = key.AsStringUnsafe();
				if (string.IsNullOrEmpty(code))
					continue;

				if (!map.Get(code).TryToString(out var text) || string.IsNullOrEmpty(text))
					continue;

				entries.TryAdd(LanguageCodes.Normalize(code), text);
			}

			return LocaleTableKey.Resolve(entries, LocalizationManager.Current?.CurrentLanguage);
		}

		private void OnStaticLanguageChanged(object? sender, string language)
		{
			LuaCallbackRegistration[] subscriptions;

			lock (_lock)
			{
				if (_subscriptions.Count == 0)
					return;

				subscriptions = [.. _subscriptions];
			}

			var code = LanguageCodes.ToDisplay(language);

			foreach (var subscription in subscriptions)
			{
				try
				{
					subscription.Function.Invoke(subscription.Context.WithoutCancellation(), new LuaValue(code));
				}
				catch (Exception ex)
				{
					Log.Error(ex, "Error running a dass.locale.on_changed callback: {Message}", ex.Message);
				}
			}
		}
	}
}
