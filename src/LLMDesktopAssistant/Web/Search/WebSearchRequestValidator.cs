using SearXSharp;

namespace LLMDesktopAssistant.Web.Search
{
	/// <summary>
	/// Validates the category and engine selection of a web search request against the engines the
	/// manager can actually run. Shared by the web-search tool and the Lua web API.
	/// </summary>
	public static class WebSearchRequestValidator
	{
		/// <summary>
		/// The category names accepted by the search requests.
		/// </summary>
		public static readonly string[] ValidCategories =
			["all", "web", "images", "videos", "news", "science", "it", "files", "socialmedia", "music", "map", "repos", "packages"];

		/// <summary>
		/// Gets the registered engines that are enabled and have all their credentials provided.
		/// </summary>
		/// <param name="manager">The search engine manager.</param>
		/// <returns>The engines the model may request.</returns>
		public static IReadOnlyList<ISearchEngine> GetUsableEngines(SearchEngineManager manager)
			=> manager.Engines.Where(engine => engine.Enabled && engine.IsApiKeysProvided).ToList();

		/// <summary>
		/// Maps a category name to <see cref="SearchCategory"/>.
		/// </summary>
		/// <param name="category">The category name from the request.</param>
		/// <returns>The matching category, or <see langword="null"/> when the name is unknown.</returns>
		public static SearchCategory? TryParseCategory(string? category)
		{
			return category?.Trim().ToLowerInvariant() switch
			{
				"all" => SearchCategory.All,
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
				_ => null,
			};
		}

		/// <summary>
		/// Validates a search request.
		/// </summary>
		/// <param name="manager">The search engine manager.</param>
		/// <param name="category">The requested category name.</param>
		/// <param name="engines">The requested engine names, or <see langword="null"/> for all usable engines.</param>
		/// <param name="searchCategory">When the request is valid, the parsed category.</param>
		/// <returns>A model-facing error message, or <see langword="null"/> when the request can be executed.</returns>
		public static string? Validate(
			SearchEngineManager manager, string? category, string[]? engines, out SearchCategory searchCategory)
		{
			searchCategory = SearchCategory.All;

			var parsedCategory = TryParseCategory(category);
			if (parsedCategory is null)
			{
				return $"Unknown search category '{category}'. Valid categories: {string.Join(", ", ValidCategories)}.";
			}
			searchCategory = parsedCategory.Value;

			var usable = GetUsableEngines(manager);
			if (engines is { Length: > 0 })
			{
				var unknown = engines
					.Where(name => !string.IsNullOrWhiteSpace(name) &&
						!usable.Any(engine => engine.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)))
					.ToList();
				if (unknown.Count > 0)
				{
					return $"Unknown search engines: {string.Join(", ", unknown)}. Use web-search_get_engines to list the available names.";
				}
			}

			if (searchCategory != SearchCategory.All)
			{
				var categoryValue = searchCategory;
				IEnumerable<ISearchEngine> candidates = usable;
				if (engines is { Length: > 0 })
				{
					candidates = candidates.Where(engine =>
						engines.Any(name => engine.Name.Equals(name?.Trim(), StringComparison.OrdinalIgnoreCase)));
				}
				if (!candidates.Any(engine => engine.SupportedCategories.Contains(categoryValue)))
				{
					return engines is { Length: > 0 }
						? $"None of the selected engines support category '{category}'."
						: $"No registered engine supports category '{category}'.";
				}
			}

			return null;
		}
	}
}
