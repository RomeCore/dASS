using AsyncLua.Values;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Provides a base class for Lua API parts (namespaces).
	/// These should be registered using <see cref="LuaApiAttribute"/>.
	/// </summary>
	public abstract class LuaApiBase : Disposable
	{
		/// <summary>
		/// Gets the API name, used for identification and dependency resolution.
		/// </summary>
		public abstract string Name { get; }

		/// <summary>
		/// Whether this Lua API cannot be disabled in addon settings.
		/// </summary>
		public virtual bool IsFixed => false;

		/// <summary>
		/// Gets the localized, display name of the API.
		/// </summary>
		public virtual LocaleKeyBase NameKey => field ??= Locale.GetConstKey(Name);

		/// <summary>
		/// Gets the model-facing short description of the API.
		/// </summary>
		public abstract string Description { get; }

		/// <summary>
		/// Gets the localized, display description of the API.
		/// </summary>
		public virtual LocaleKeyBase DescriptionKey => field ??= Locale.GetConstKey(Description);

		/// <summary>
		/// Gets the name of the Lua namespace for this API. Examples: "dass.agent", "fs", "image", etc.
		/// </summary>
		public virtual string? Namespace => null;

		/// <summary>
		/// Gets the manuals for this API. If null, no manuals are provided.
		/// These are used for LLM to understand what functions/properties are available in this API.
		/// </summary>
		public virtual string? Manuals => null;

		/// <summary>
		/// Gets the version of this API. Defaults to the current application version.
		/// </summary>
		public virtual SemanticVersion Version => SemanticVersion.From(App.Version);

		/// <summary>
		/// Populates the given Lua table with this API's functions and properties.
		/// </summary>
		/// <param name="globals">The global Lua table to populate.</param>
		/// <param name="ns">The namespace Lua table to populate. This is located at <see cref="Namespace"/> in the global table.</param>
		/// <param name="luaService">The Lua service instance that have called this method.</param>
		/// <returns>The handlers that undo this part, or <see langword="null"/> when it registers nothing to undo.</returns>
		public abstract LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService);
	}
}
