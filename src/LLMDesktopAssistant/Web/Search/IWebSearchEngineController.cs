using SearXSharp;

namespace LLMDesktopAssistant.Web.Search
{
	/// <summary>
	/// Applies the web search settings to the registered search engines: enable state and weight
	/// are written straight onto the engine, so a change takes effect on the next search.
	/// </summary>
	public interface IWebSearchEngineController
	{
		/// <summary>
		/// Gets the registered search engines.
		/// </summary>
		IReadOnlyList<ISearchEngine> Engines { get; }

		/// <summary>
		/// Applies the stored settings to the specified engine.
		/// </summary>
		/// <param name="engine">The engine to update.</param>
		void Apply(ISearchEngine engine);

		/// <summary>
		/// Applies the stored settings to every registered engine.
		/// </summary>
		void ApplyAll();

		/// <summary>
		/// Clears the enable and weight overrides of every engine and reapplies the defaults.
		/// Credentials are kept.
		/// </summary>
		void ResetToDefaults();
	}
}
