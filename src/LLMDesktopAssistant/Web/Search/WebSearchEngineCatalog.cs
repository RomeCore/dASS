using LLMDesktopAssistant.ApiKeys;
using LLMDesktopAssistant.Settings.Application;
using SearXSharp;

namespace LLMDesktopAssistant.Web.Search
{
	/// <summary>
	/// Describes one credential field of a search engine: how it is edited in the settings page and
	/// which SearXSharp token registry key it supplies.
	/// </summary>
	public sealed class WebSearchCredentialField
	{
		/// <summary>
		/// Gets the key of the field inside the engine settings (for example "key" or "cx").
		/// </summary>
		public required string FieldKey { get; init; }

		/// <summary>
		/// Gets the localization key of the field label.
		/// </summary>
		public required string LabelKey { get; init; }

		/// <summary>
		/// Gets a value indicating whether the field holds a secret stored as an API key reference.
		/// </summary>
		public bool IsSecret { get; init; }

		/// <summary>
		/// Gets the SearXSharp token registry key the field supplies, or <see langword="null"/> when
		/// the value is not read from the registry (the SearXNG instance URL).
		/// </summary>
		public string? RegistryKey { get; init; }

		/// <summary>
		/// Gets the localization key of the placeholder shown while the field is empty.
		/// </summary>
		public string? PlaceholderKey { get; init; }
	}

	/// <summary>
	/// The static knowledge about the search engines the application ships with: the default enable
	/// state and weights, the credential fields of paid engines and the mapping of those fields to the
	/// SearXSharp token registry.
	/// </summary>
	public static class WebSearchEngineCatalog
	{
		/// <summary>
		/// The engine names enabled by default: the engines the application registered before the
		/// per-engine settings existed.
		/// </summary>
		public static readonly IReadOnlySet<string> DefaultEnabledEngines = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			// Web
			"google", "bing", "brave", "duckduckgo", "yandex", "qwant", "startpage", "mojeek", "searxng", "ask", "yahoo",
			// Images
			"google images", "bing images", "pixabay", "pexels", "unsplash", "flickr", "deviantart", "pixiv", "wallhaven",
			"wikicommons", "pinterest", "imgur", "artstation",
			// Videos
			"youtube", "dailymotion", "vimeo", "bilibili", "google videos", "bing_videos", "odysee", "peertube", "rumble",
			// News
			"google news", "bing news", "reuters", "yahoo news",
			// Maps
			"openstreetmap", "photon",
			// Science
			"googlescholar", "wikipedia", "arxiv", "pubmed", "semanticscholar", "openalex", "wolframalpha",
			// Music
			"spotify", "soundcloud", "bandcamp", "deezer", "genius", "mixcloud", "yandex_music", "podcastindex", "fyyd",
			// Packages and repositories
			"nuget", "npm", "pypi", "crates", "dockerhub", "hex", "pkg_go_dev", "metacpan", "alpinelinux", "fdroid",
			// Social media
			"reddit", "mastodon", "lemmy",
			// Shopping and entertainment
			"imdb", "ebay",
			// Books
			"goodreads", "openlibrary",
			// Files and torrents
			"annasarchive", "zlibrary", "1337x", "piratebay", "kickass", "nyaa",
		};

		/// <summary>
		/// The names of the paid engines that only work when their credentials are provided.
		/// </summary>
		public static readonly IReadOnlySet<string> PaidEngines = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"anysearch", "bocha", "braveapi", "core", "dataforseo", "deepseek", "exaapi", "firecrawl", "googlecse",
			"jina", "kagi", "langsearch", "linkup", "marginalia", "mojeekapi", "parallel", "perplexity", "searchapi",
			"serpapi", "serper", "serply", "springer", "tavily", "unifuncs", "yandex_api", "you",
		};

		private static readonly Dictionary<string, (string EngineName, WebSearchCredentialField Field)> _registryFields = BuildRegistryFields();

		private static Dictionary<string, (string EngineName, WebSearchCredentialField Field)> BuildRegistryFields()
		{
			var map = new Dictionary<string, (string, WebSearchCredentialField)>(StringComparer.OrdinalIgnoreCase);
			foreach (var engineName in PaidEngines)
			{
				foreach (var field in GetCredentialFields(engineName))
				{
					if (field.RegistryKey is not null)
						map[field.RegistryKey] = (engineName, field);
				}
			}
			return map;
		}

		/// <summary>
		/// Gets the default weight of the engine when no override is configured: paid engines outrank
		/// free scrapers, the SearXNG family sits in between.
		/// </summary>
		/// <param name="engineName">The engine name.</param>
		/// <returns>The default rank weight.</returns>
		public static double GetDefaultWeight(string engineName) =>
			PaidEngines.Contains(engineName) ? 5.0
			: engineName is "searxng" or "searxscrap" ? 2.5
			: 1.0;

		/// <summary>
		/// Gets the default enable state of the engine when no override is configured: the curated
		/// default list, or a paid engine whose credentials are all provided.
		/// </summary>
		/// <param name="engine">The engine to resolve the state for.</param>
		/// <returns><see langword="true"/> when the engine is enabled by default.</returns>
		public static bool GetDefaultEnabled(ISearchEngine engine) =>
			DefaultEnabledEngines.Contains(engine.Name)
			|| (PaidEngines.Contains(engine.Name) && engine.IsApiKeysProvided);

		/// <summary>
		/// Resolves the effective enable state: the explicit override when set, otherwise the default.
		/// </summary>
		/// <param name="engine">The engine to resolve the state for.</param>
		/// <param name="settings">The web search settings.</param>
		/// <returns><see langword="true"/> when the engine should take part in searches.</returns>
		public static bool GetEffectiveEnabled(ISearchEngine engine, WebSearchSettings settings)
		{
			if (settings.Engines.TryGetValue(engine.Name, out var engineSettings) && engineSettings.Enabled is bool enabled)
				return enabled;
			return GetDefaultEnabled(engine);
		}

		/// <summary>
		/// Resolves the effective rank weight: the explicit override when set, otherwise the default.
		/// </summary>
		/// <param name="engine">The engine to resolve the weight for.</param>
		/// <param name="settings">The web search settings.</param>
		/// <returns>The weight applied to the engine results.</returns>
		public static double GetEffectiveWeight(ISearchEngine engine, WebSearchSettings settings)
		{
			if (settings.Engines.TryGetValue(engine.Name, out var engineSettings) && engineSettings.Weight is double weight)
				return weight;
			return GetDefaultWeight(engine.Name);
		}

		/// <summary>
		/// Gets the credential fields of an engine, in the order they are edited.
		/// </summary>
		/// <param name="engineName">The engine name.</param>
		/// <returns>The credential fields, empty for an engine that needs none.</returns>
		public static IReadOnlyList<WebSearchCredentialField> GetCredentialFields(string engineName)
		{
			if (engineName.Equals("googlecse", StringComparison.OrdinalIgnoreCase))
			{
				return
				[
					new() { FieldKey = "key", LabelKey = "appsettings.search.field.api_key", IsSecret = true, RegistryKey = "googlecse" },
					new() { FieldKey = "cx", LabelKey = "appsettings.search.field.cx", RegistryKey = "googlecse.cx" },
				];
			}

			if (engineName.Equals("yandex_api", StringComparison.OrdinalIgnoreCase))
			{
				return
				[
					new() { FieldKey = "key", LabelKey = "appsettings.search.field.api_key", IsSecret = true, RegistryKey = "yandex_api" },
					new() { FieldKey = "folderId", LabelKey = "appsettings.search.field.folderId", RegistryKey = "yandex_api.folderId" },
				];
			}

			if (engineName.Equals("dataforseo", StringComparison.OrdinalIgnoreCase))
			{
				return
				[
					new() { FieldKey = "login", LabelKey = "appsettings.search.field.login", RegistryKey = "dataforseo" },
					new() { FieldKey = "password", LabelKey = "appsettings.search.field.password", IsSecret = true, RegistryKey = "dataforseo.password" },
					new() { FieldKey = "location", LabelKey = "appsettings.search.field.location", RegistryKey = "dataforseo.location", PlaceholderKey = "appsettings.search.placeholder.location" },
				];
			}

			if (engineName.Equals("searxng", StringComparison.OrdinalIgnoreCase) || engineName.Equals("searxscrap", StringComparison.OrdinalIgnoreCase))
			{
				return
				[
					new() { FieldKey = "url", LabelKey = "appsettings.search.field.url", PlaceholderKey = "appsettings.search.placeholder.url" },
				];
			}

			if (PaidEngines.Contains(engineName))
			{
				return
				[
					new() { FieldKey = "key", LabelKey = "appsettings.search.field.api_key", IsSecret = true, RegistryKey = engineName },
				];
			}

			return [];
		}

		/// <summary>
		/// Returns the settings of the engine, creating an empty entry when the engine has none yet.
		/// </summary>
		/// <param name="settings">The web search settings.</param>
		/// <param name="engineName">The engine name.</param>
		/// <returns>The engine settings entry.</returns>
		public static WebSearchEngineSettings GetOrCreateEngineSettings(WebSearchSettings settings, string engineName)
		{
			if (settings.Engines.TryGetValue(engineName, out var engineSettings))
				return engineSettings;
			engineSettings = new WebSearchEngineSettings();
			settings.Engines[engineName] = engineSettings;
			return engineSettings;
		}

		/// <summary>
		/// Resolves a SearXSharp token registry entry from the search engine settings: secret fields
		/// are read through the API key manager, plain fields straight from the settings.
		/// </summary>
		/// <param name="registryKey">The registry key requested by the engine (the engine name or its suffixed key).</param>
		/// <param name="settings">The web search settings.</param>
		/// <param name="apiKeys">The API key manager resolving secret references.</param>
		/// <returns>The token value, or <see langword="null"/> when the credential is not configured.</returns>
		public static string? ResolveToken(string registryKey, WebSearchSettings settings, IApiKeyManagerService apiKeys)
		{
			if (!_registryFields.TryGetValue(registryKey, out var entry))
				return null;

			if (!settings.Engines.TryGetValue(entry.EngineName, out var engineSettings))
				return null;

			if (entry.Field.IsSecret)
			{
				return engineSettings.KeyIds.TryGetValue(entry.Field.FieldKey, out var keyId) && keyId != Guid.Empty
					? apiKeys.ResolveKey(keyId)?.Trim()
					: null;
			}

			return engineSettings.Values.TryGetValue(entry.Field.FieldKey, out var value) && !string.IsNullOrWhiteSpace(value)
				? value.Trim()
				: null;
		}

		/// <summary>
		/// Resolves the SearXNG instance URL of the engine, or <see langword="null"/> to fall back to
		/// the built-in instance rotation.
		/// </summary>
		/// <param name="engineName">The SearXNG engine name.</param>
		/// <param name="settings">The web search settings.</param>
		/// <returns>The configured instance URL, or <see langword="null"/> when empty.</returns>
		public static string? GetSearxTargetUrl(string engineName, WebSearchSettings settings) =>
			settings.Engines.TryGetValue(engineName, out var engineSettings)
			&& engineSettings.Values.TryGetValue("url", out var url)
			&& !string.IsNullOrWhiteSpace(url)
				? url.Trim()
				: null;
	}
}
