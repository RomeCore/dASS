using LLMDesktopAssistant.ApiKeys;
using LLMDesktopAssistant.Web.Search;
using LLMDesktopAssistant.Settings.Application;
using SearXSharp;

namespace LLMDesktopAssistant.Services.Configurators
{
	/// <summary>
	/// Registers the search engine manager with every SearXSharp engine, wired to the web search
	/// settings (enable state, weights and credentials).
	/// </summary>
	[ServiceConfigurator]
	public class SearXSharpConfigurator : ServiceConfigurator
	{
		/// <inheritdoc/>
		public override void Configure(IServiceCollection services)
		{
			services.AddSingleton<SearXSharp.ILogger, SearXSharpLoggerAdapter>();
			services.AddSingleton<SearchEngineManager>(sp =>
			{
				var logger = sp.GetRequiredService<SearXSharp.ILogger>();
				logger = SearXSharp.EmptyLogger.Instance; // Disable logging for now.
				var apiKeys = sp.GetRequiredService<IApiKeyManagerService>();
				var settings = ApplicationSettingsAccessor.ApplicationSettings.WebSearch;

				// Tokens are resolved from the settings on every request, so a changed key starts
				// working on the next search without re-registering the engines.
				var tokens = TokenAccessor.CreateDelegateRegistry(
					name => WebSearchEngineCatalog.ResolveToken(name, settings, apiKeys));

				var manager = new SearchEngineManager(logger);

				var engines = SearchEngines.AllEngines(logger, tokens)
					.Where(engine => engine.Name is not ("searxng" or "searxscrap"))
					.ToList();
				engines.Add(SearchEngines.Searx(
					TokenAccessor.CreateDelegateAccessor(() => WebSearchEngineCatalog.GetSearxTargetUrl("searxng", settings)),
					logger));
				engines.Add(SearchEngines.SearxScrap(
					TokenAccessor.CreateDelegateAccessor(() => WebSearchEngineCatalog.GetSearxTargetUrl("searxscrap", settings)),
					logger));

				foreach (var engine in engines)
				{
					engine.Enabled = WebSearchEngineCatalog.GetEffectiveEnabled(engine, settings);
					engine.Weight = WebSearchEngineCatalog.GetEffectiveWeight(engine, settings);
					manager.RegisterEngine(engine);
				}

				return manager;
			});
		}
	}
}
