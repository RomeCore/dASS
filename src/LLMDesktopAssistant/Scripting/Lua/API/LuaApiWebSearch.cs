using System.Globalization;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;
using SearXSharp;
using SearXSharp.Models;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for web search: <c>web.search()</c>.
	/// Registered in the global <c>web</c> namespace.
	/// Returns structured result tables instead of formatted text.
	/// </summary>
	[LuaApi(chatScoped: false)]
	public class LuaApiWebSearch : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "web-search";

		/// <inheritdoc/>
		public override string Description => "Searches the web through several engines and returns structured result tables for pages, images, news and other categories.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.web-search");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.web-search.description");

		/// <inheritdoc />
		public override string? Namespace => "web";

		/// <inheritdoc />
		public override string? Manuals => """
			--- web - web search API

			Provides web search functionality returning structured results.
			All results are returned as tables (objects) with named fields.

			FUNCTIONS:

			--- async web.search(query, [options])
			  Searches the web using all available search engines.
			  Must be called with await.

			  Parameters:
			    - query: string (required) - The search query
			    - options: table (optional) - Optional parameters:
			      - page: number (default: 1) - Page number (1-10)
			      - language: string (default: "auto") - Language code, "auto", "en", "ru", "fr" etc.
			      - timeRange: string (default: "") - "day", "week", "month", "year" or ""
			      - safeSearch: string (default: "none") - "none", "moderate", "strict"
			      - category: string (default: "web") - Search category. Available values:
			        "all" - all categories (General)
			        "web" - web pages
			        "images" - image search
			        "videos" - video search
			        "news" - news articles
			        "science" - scientific publications
			        "it" - information technology (repos, code)
			        "files" - file hosting & downloads
			        "socialmedia" - social media content
			        "music" - music & audio
			        "map" - maps & geographic content
			        "repos" - code repositories (GitHub, GitLab)
			        "packages" - software packages (npm, PyPI, Docker)
			      - engines: table (optional) - Array of engine names (e.g. {"google", "bing"})
			      - maxResults: number (default: 10) - Max results per engine (1-50)

			  Returns: table with:
			    - results: array of result tables (see below)
			    - suggestions: array of strings or nil
			    - corrections: array of strings or nil
			    - total_results: number or nil
			    - engine_timings: array of strings
			    - unresponsive_engines: array of strings
			    - supports_paging: boolean

			  Each result table contains all fields from SearchResult:

			  Core fields:
			    - url (string)
			    - title (string)
			    - content (string)
			    - engine (string)
			    - engines (table of strings)
			    - template (string)
			    - score (number)
			    - type (string: "Default", "Image", "Video", etc.)
			    - category (string: "Web", "Images", "News", etc.)

			  Media fields:
			    - thumbnail (string or nil)
			    - img_src (string or nil)
			    - iframe_src (string or nil)
			    - audio_src (string or nil)

			  Time fields:
			    - published_date (string in ISO format or nil)
			    - duration (string "HH:MM:SS" or nil)

			  Metadata fields:
			    - author (string or nil)
			    - metadata (string or nil)
			    - source (string or nil)
			    - views (number or nil)
			    - position (number)
			    - seed, leech (number)
			    - magnet_link (string or nil)
			    - latitude, longitude (number)
			    - doi, journal, comments, pdf_url, pages, volume, number (string or nil)
			    - authors, tags (table or nil)

			EXAMPLES:

			  -- Simple search
			  local r = await web.search("weather in London")
			  for _, res in ipairs(r.results) do
			    print(res.title .. " - " .. res.url)
			  end

			  -- Search with options
			  local r = await web.search("Lua programming", {
			    engines = { "google", "bing" },
			    maxResults = 5,
			    category = "web"
			  })

			  -- Search images
			  local imgs = await web.search("cats", {
			    category = "images",
			    maxResults = 10
			  })
			  for _, img in ipairs(imgs.results) do
			    print(img.title .. " [" .. (img.resolution or "?") .. "]")
			  end
			""";

		private readonly SearchEngineManager _searchManager;

		public LuaApiWebSearch(SearchEngineManager searchManager)
		{
			_searchManager = searchManager;
		}

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["search"] = new LuaCallbackFunction(SearchAsync);
			return null;
		}

		private async Task<LuaValue[]> SearchAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "web.search", "query", "[options]");
			var query = args.Require<string>(0);
			var options = args.OptionalOptions(1);

			// Defaults
			int page = 1;
			string language = "auto";
			string? timeRange = null;
			string safeSearch = "none";
			string category = "web";
			string[]? engines = null;
			int maxResults = 10;

			if (options is { } opts)
			{
				if (opts.Optional<double>("page") is { } pageVal)
					page = (int)pageVal;
				if (opts.Optional<string>("language") is { } langVal)
					language = langVal;
				if (opts.Optional<string>("timeRange") is { } trVal)
					timeRange = trVal;
				if (opts.Optional<string>("safeSearch") is { } ssVal)
					safeSearch = ssVal;
				if (opts.Optional<string>("category") is { } catVal)
					category = catVal;
				if (opts.Optional<double>("maxResults") is { } mrVal)
					maxResults = (int)mrVal;
				if (opts.Optional<LuaTable>("engines") is { } engVal)
				{
					var engList = new List<string>();
					foreach (var e in engVal.Values)
					{
						if (e.TryRead(out string es))
							engList.Add(es);
					}
					if (engList.Count > 0)
						engines = engList.ToArray();
				}
			}

			var searchQuery = BuildSearchQuery(query, page, language, timeRange, safeSearch, category, engines, maxResults);

			SearchResultList resultList;
			try
			{
				resultList = await _searchManager.SearchAllAsync(searchQuery, ctx.CancellationToken);
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"Web search failed: {ex.Message}");
			}

			var rootTable = new LuaTable();

			var resultsArray = new LuaTable();
			int idx = 1;
			foreach (var result in resultList.Results)
			{
				resultsArray[idx] = ResultToTable(result);
				idx++;
			}
			rootTable["results"] = resultsArray;

			if (resultList.Suggestions is { Count: > 0 } suggestions)
				rootTable["suggestions"] = new LuaValue(StringArrayToTable(suggestions));
			if (resultList.Corrections is { Count: > 0 } corrections)
				rootTable["corrections"] = new LuaValue(StringArrayToTable(corrections));
			if (resultList.TotalResults.HasValue)
				rootTable["total_results"] = new LuaValue(resultList.TotalResults.Value);

			var timingsArray = new LuaTable();
			for (int i = 0; i < resultList.EngineTimings.Count; i++)
			{
				var t = resultList.EngineTimings[i];
				timingsArray[i + 1] = new LuaValue($"{t.Engine} ({t.TotalTime}ms)");
			}
			rootTable["engine_timings"] = timingsArray;

			var unresponsiveArray = new LuaTable();
			for (int i = 0; i < resultList.UnresponsiveEngines.Count; i++)
			{
				var u = resultList.UnresponsiveEngines[i];
				unresponsiveArray[i + 1] = new LuaValue($"{u.Engine}: {u.ErrorType}{(u.IsSuspended ? " (suspended)" : "")}");
			}
			rootTable["unresponsive_engines"] = unresponsiveArray;

			rootTable["supports_paging"] = LuaValue.FromBoolean(resultList.SupportsPaging);

			return [rootTable];
		}

		private static LuaTable ResultToTable(SearchResult r)
		{
			var t = new LuaTable();

			SetField(t, "url", r.Url);
			SetField(t, "title", r.Title);
			SetField(t, "content", r.Content);
			SetField(t, "engine", r.Engine);
			SetField(t, "template", r.Template);
			t["score"] = new LuaValue(r.Score);
			SetField(t, "type", r.Type.ToString());
			SetField(t, "category", r.Category.ToString());

			SetField(t, "thumbnail", r.Thumbnail);
			SetField(t, "img_src", r.ImgSrc);
			SetField(t, "iframe_src", r.IframeSrc);
			SetField(t, "audio_src", r.AudioSrc);

			if (r.PublishedDate.HasValue)
				t["published_date"] = new LuaValue(r.PublishedDate.Value.ToString("O", CultureInfo.InvariantCulture));
			if (r.Duration.HasValue && r.Duration.Value > TimeSpan.Zero)
				t["duration"] = new LuaValue(r.Duration.Value.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture));

			SetField(t, "author", r.Author);
			SetField(t, "metadata", r.Metadata);
			SetField(t, "source", r.Source);
			if (r.Views.HasValue)
				t["views"] = new LuaValue(r.Views.Value);
			SetField(t, "resolution", r.Resolution);

			var engArr = new LuaTable();
			int i = 1;
			foreach (var e in r.Engines)
			{
				engArr[i] = new LuaValue(e);
				i++;
			}
			if (i == 1)
				engArr[i] = new LuaValue(r.Engine);
			t["engines"] = engArr;
			t["position"] = new LuaValue(r.Position);

			t["seed"] = new LuaValue(r.Seed);
			t["leech"] = new LuaValue(r.Leech);
			SetField(t, "magnet_link", r.MagnetLink);
			t["latitude"] = new LuaValue(r.Latitude);
			t["longitude"] = new LuaValue(r.Longitude);

			SetField(t, "doi", r.Doi);
			if (r.Authors is { Count: > 0 } authors)
				t["authors"] = new LuaValue(StringArrayToTable(authors));
			SetField(t, "journal", r.Journal);
			if (r.Tags is { Count: > 0 } tags)
				t["tags"] = new LuaValue(StringArrayToTable(tags));
			SetField(t, "comments", r.Comments);
			SetField(t, "pdf_url", r.PdfUrl);
			SetField(t, "pages", r.Pages);
			SetField(t, "volume", r.Volume);
			SetField(t, "number", r.Number);

			return t;
		}

		private static void SetField(LuaTable t, string key, string? value)
		{
			if (value != null)
				t[key] = new LuaValue(value);
		}

		private static LuaTable StringArrayToTable(IReadOnlyList<string> list)
		{
			var arr = new LuaTable();
			for (int i = 0; i < list.Count; i++)
				arr[i + 1] = new LuaValue(list[i]);
			return arr;
		}

		private static SearchQuery BuildSearchQuery(
			string query, int page, string language, string? timeRange, string safeSearch,
			string category, string[]? engines, int maxResults)
		{
			var searchCategory = category?.ToLowerInvariant() switch
			{
				"all" => SearchCategory.General,
				"web" => SearchCategory.Web,
				"images" => SearchCategory.Images,
				"videos" => SearchCategory.Videos,
				"news" => SearchCategory.News,
				"science" => SearchCategory.Science,
				"it" => SearchCategory.IT,
				"files" => SearchCategory.Files,
				"socialmedia" => SearchCategory.SocialMedia,
				"music" => SearchCategory.Music,
				"map" => SearchCategory.Map,
				"repos" => SearchCategory.Repos,
				"packages" => SearchCategory.Packages,
				_ => SearchCategory.General,
			};

			var safeSearchLevel = safeSearch switch
			{
				"none" => SafeSearchLevel.None,
				"moderate" => SafeSearchLevel.Moderate,
				"strict" => SafeSearchLevel.Strict,
				_ => SafeSearchLevel.None,
			};

			TimeRange? parsedTimeRange = timeRange?.ToLowerInvariant() switch
			{
				"day" => TimeRange.Day,
				"week" => TimeRange.Week,
				"month" => TimeRange.Month,
				"year" => TimeRange.Year,
				_ => null,
			};

			return new SearchQuery
			{
				Query = query,
				Page = page,
				Category = searchCategory,
				Language = language,
				TimeRange = parsedTimeRange,
				SafeSearch = safeSearchLevel,
				Engines = engines,
				MaxResults = maxResults,
				TimeoutSeconds = 5.0,
			};
		}
	}
}
