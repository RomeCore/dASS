using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Settings.Application;
using SearXSharp;

namespace LLMDesktopAssistant.Web.Search
{
	/// <summary>
	/// Applies the web search settings to the engines registered in the <see cref="SearchEngineManager"/>.
	/// </summary>
	/// <param name="manager">The search engine manager holding the registered engines.</param>
	[Service(typeof(IWebSearchEngineController))]
	public class WebSearchEngineController(SearchEngineManager manager) : IWebSearchEngineController
	{
		private static WebSearchSettings Settings => ApplicationSettingsAccessor.ApplicationSettings.WebSearch;

		/// <inheritdoc/>
		public IReadOnlyList<ISearchEngine> Engines => manager.Engines;

		/// <inheritdoc/>
		public void Apply(ISearchEngine engine)
		{
			var settings = Settings;
			engine.Enabled = WebSearchEngineCatalog.GetEffectiveEnabled(engine, settings);
			engine.Weight = WebSearchEngineCatalog.GetEffectiveWeight(engine, settings);
		}

		/// <inheritdoc/>
		public void ApplyAll()
		{
			foreach (var engine in manager.Engines)
				Apply(engine);
		}

		/// <inheritdoc/>
		public void ResetToDefaults()
		{
			var settings = Settings;
			foreach (var engineSettings in settings.Engines.Values)
			{
				engineSettings.Enabled = null;
				engineSettings.Weight = null;
			}

			// Drop entries that no longer hold anything (credentials are kept).
			var emptyNames = settings.Engines
				.Where(pair => pair.Value.KeyIds.Count == 0 && pair.Value.Values.Count == 0)
				.Select(pair => pair.Key)
				.ToList();
			foreach (var name in emptyNames)
				settings.Engines.Remove(name);

			ApplyAll();
		}
	}
}
