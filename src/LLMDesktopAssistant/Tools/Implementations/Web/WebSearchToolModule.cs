using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Web.Search;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Support;
using LLMDesktopAssistant.Utils;
using Material.Icons;
using RCLargeLanguageModels.Json.Schema;
using SearXSharp;
using SearXSharp.Models;

namespace LLMDesktopAssistant.Tools.Implementations.Web
{
	/// <summary>
	/// Tool module that provides web search capabilities to the AI assistant
	/// using the built-in search engines (Google, Bing, etc.).
	/// Replaces the external SearXNG dependency with native C# search engine implementations.
	/// Based on SearXNG's engine architecture with multiple parallel search backends.
	/// </summary>
	[ToolModule(chatScoped: false)]
	public class WebSearchToolModule : ToolModule
	{
		private readonly SearchEngineManager _searchManager;

		/// <summary>
		/// Initializes a new instance of the <see cref="WebSearchToolModule"/> class.
		/// </summary>
		/// <param name="searchManager">The search engine manager that orchestrates all registered engines.</param>
		public WebSearchToolModule(SearchEngineManager searchManager)
		{
			_searchManager = searchManager;

			AddTool(new ToolInitializationInfo
			{
				Executor = GetEngines,
				Icon = MaterialIconKind.SearchExpand,
				Name = "web-search_get_engines",
				Description = """
					Gets list of available search engines that can be used in `web-search`.
					""",
				NameKey = Locale.GetKey("tool.name.web-search_get_engines"),
				DescriptionKey = Locale.GetKey("tool.description.web-search_get_engines"),
				CategoryKey = Locale.GetKey("tool.category.web"),
				CategoryIcon = MaterialIconKind.Web,
				DefaultExpectedBehaviour = ToolBehaviour.None
			});

			AddTool(new ToolInitializationInfo
			{
				Executor = Search,
				StreamingAnalyzer = SearchStreaming,
				Icon = MaterialIconKind.Search,
				Name = "web-search",
				Description = """
					Search through the web using embedded SearXNG and web scraping techniques.
					Returns results from multiple search engines (Google, Bing, etc.).
					""",
				NameKey = Locale.GetKey("tool.name.web-search"),
				DescriptionKey = Locale.GetKey("tool.description.web-search"),
				CategoryKey = Locale.GetKey("tool.category.web"),
				CategoryIcon = MaterialIconKind.Web,
				DefaultExpectedBehaviour = ToolBehaviour.InternetAccess
			});
		}

		private ToolExecutionResult GetEngines(IToolExecutionContext ctx)
		{
			ctx.Call.UseMarkdown = true;

			var sb = new StringBuilder();
			int counter = 0;
			foreach (var engine in WebSearchRequestValidator.GetUsableEngines(_searchManager))
			{
				counter++;
				sb.AppendLine($"{counter}. **{engine.Name}**: *{engine.DisplayName}*");
				sb.AppendLine($"  Supported categories: {string.Join(", ",
					engine.SupportedCategories.Select(c => c.ToString().ToLower().Replace("general", "all")))}");
				if (engine.SupportsPaging)
					sb.AppendLine($"  Supports paging, max pages: {(engine.MaxPages == 0 ? "unlimited" : engine.MaxPages)}");
				if (engine.SupportsSafeSearch)
					sb.AppendLine($"  Supports safe search");
				if (engine.SupportsTimeRange)
					sb.AppendLine($"  Supports time range");
				sb.AppendLine();
			}
			ctx.Call.SetResult(sb.ToString());

			return ToolExecutionResult.Succeeded;
		}

		private StreamingToolAnalysisResult SearchStreaming(
			string? query,
			IToolExecutionContext ctx)
		{
			ctx.Call.SetStatusTitle($"**{(query ?? "?").MarkupEscape()}**");
			return StreamingToolAnalysisResult.Continue;
		}

		/// <summary>
		/// Performs a search across all available search engines with the specified category.
		/// Returns ALL non-default fields from SearchResult for rich metadata.
		/// </summary>
		private async Task<ToolExecutionResult> Search(
			IToolExecutionContext ctx,
			[Description("The query to search by")] [MainArgument] string query,
			[Description("Whether to return metadata such as authors, tags, science paper fields, etc.")] bool metadata = false,
			[Description("Whether to truncate content from snippets.")] bool truncate = true,
			[Description("The page number to return results for (1-based)"), Range(1, 10)] int page = 1,
			[Description("Language code (auto, en, ru, etc.)")] string language = "auto",
			[Description("Time range filter: day, week, month, year, or empty for no filter")]
			[Enum(["", "day", "week", "month", "year"])] string timeRange = "",
			[Description("Safe search level: none, moderate, strict")]
			[Enum(["none", "moderate", "strict"])] string safeSearch = "none",
			[Description("Search category.")]
			[Enum(["all", "web", "images", "videos", "news", "science", "it", "files", "socialmedia", "music", "map", "repos", "packages"])] string category = "web",
			[Description("The engines to use for the search. If null, all available engines are used. It's not recommended to limit engines to a few amount, as this can lead to incomplete results.")] string[]? engines = null,
			[Description("Maximum number of results (per engine) to return"), Range(1, 50)] int maxResults = 10,
			CancellationToken ct = default)
		{
			ctx.Call.SetStatusTitle($"**{query.MarkupEscape()}**");
			ctx.Call.UseMarkdown = true;

			try
			{
				var validationError = ValidateRequest(category, engines, out var searchCategory);
				if (validationError is not null)
				{
					ctx.Call.SetStatusIcon(MaterialIconKind.SearchMinus);
					ctx.Call.SetResult(validationError);
					return ToolExecutionResult.Failed;
				}

				var searchQuery = BuildSearchQuery(query, page, language, timeRange, safeSearch, searchCategory, engines, maxResults);
				var resultList = await _searchManager.SearchAllAsync(searchQuery, ct);

				if (resultList.Results.Count == 0 && resultList.UnresponsiveEngines.Count > 0)
				{
					var errors = string.Join("; ", resultList.UnresponsiveEngines.Select(e =>
						$"{e.Engine}: {e.ErrorType}{(e.IsSuspended ? " (suspended)" : "")}"));

					ctx.Call.SetStatusIcon(MaterialIconKind.SearchMinus);
					ctx.Call.SetResult($"All search engines failed: {errors}");
					return ToolExecutionResult.Failed;
				}

				var allEngines = resultList.Results
					.SelectMany(r => r.Engines.Count > 0 ? r.Engines : [r.Engine])
					.Concat(resultList.EngineTimings.Select(e => e.Engine))
					.Concat(resultList.UnresponsiveEngines.Select(e => e.Engine))
					.Distinct(StringComparer.OrdinalIgnoreCase)
					.ToList();
				// Count through the merged engine list: grouping by the primary engine reports zero
				// for an engine whose hits were merged into another engine's result.
				var engineResults = resultList.Results
					.SelectMany(r => r.Engines.Count > 0 ? r.Engines.Select(e => (r, e)) : [(r, r.Engine)])
					.GroupBy(pair => pair.e, StringComparer.OrdinalIgnoreCase)
					.ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);
				var engineTimings = resultList.EngineTimings.ToDictionary(e => e.Engine, e => e.TotalTime, StringComparer.OrdinalIgnoreCase);
				// Only engines that actually produced results: the ones that failed are named in the note at the end.
				var engineInfos = allEngines.Select(e =>
				{
					if (!engineResults.TryGetValue(e, out var resultCount))
						resultCount = 0;
					var timing = engineTimings.TryGetValue(e, out var totalTime) && !double.IsNaN(totalTime)
						? $"{totalTime.ToString("F0", CultureInfo.InvariantCulture)}ms"
						: null;
					return (Name: e, Count: resultCount, Timing: timing);
				}).Where(t => t.Count > 0).OrderByDescending(t => t.Count).ToList();

				var sb = new StringBuilder();
				var enginesInfo = engineInfos.Count > 0
					? string.Join(", ", engineInfos.Select(t => t.Timing is null ? $"{t.Name} ({t.Count} results)" : $"{t.Name} ({t.Count} results, {t.Timing})"))
					: "none";

				sb.AppendLine($"**Search results for \"{query}\"** (engines: {enginesInfo})");
				sb.AppendLine();

				// The 'all' category mixes incomparable scores; keep its results grouped by category.
				IEnumerable<SearchResult> results = searchQuery.Category != SearchCategory.All
					? resultList.Results.OrderBy(r => r.Category == searchQuery.Category ? 0 : 1)
					: resultList.Results.GroupBy(r => r.Category).SelectMany(g => g.OrderByDescending(r => r.Score));

				var displayLimit = maxResults * 3;
				var briefDisplayLimit = maxResults * 6;
				var count = 0;
				foreach (var result in results)
				{
					if (count >= briefDisplayLimit)
						break;

					count++;
					sb.AppendLine($"**{count}. [{result.Title}]({result.Url})**");

					if (count >= displayLimit)
						continue;

					// Content
					if (!string.IsNullOrEmpty(result.Content))
					{
						if (truncate)
							sb.AppendLine($"  {result.Content.Truncate(500)}");
						else
							sb.AppendLine($"  {result.Content}");
					}

					if (!metadata)
						continue;

					// Engine(s)
					var engine = result.Engines.Count > 0 ? result.Engines.First() : result.Engine;
					if (result.Engines.Count > 1)
						sb.AppendLine($"  *Engines: {string.Join(", ", result.Engines)}*");
					else if (!string.IsNullOrEmpty(engine))
						sb.AppendLine($"  *Engine: {engine}*");

					// Source & Metadata
					if (!string.IsNullOrEmpty(result.Source))
						sb.AppendLine($"  Source: {result.Source}");
					if (!string.IsNullOrEmpty(result.Metadata))
						sb.AppendLine($"  Metadata: {result.Metadata}");

					// Author
					if (!string.IsNullOrEmpty(result.Author))
						sb.AppendLine($"  Author: {result.Author}");

					// Published date
					if (result.PublishedDate.HasValue)
						sb.AppendLine($"  Published: {result.PublishedDate:yyyy-MM-dd}");

					// Duration (video/audio)
					if (result.Duration.HasValue && result.Duration.Value > TimeSpan.Zero)
						sb.AppendLine($"  Duration: {result.Duration:hh\\:mm\\:ss}");

					// Image fields
					if (!string.IsNullOrEmpty(result.ImgSrc))
						sb.AppendLine($"  Image URL: {result.ImgSrc}");
					if (!string.IsNullOrEmpty(result.Thumbnail))
						sb.AppendLine($"  Thumbnail: {result.Thumbnail}");
					if (!string.IsNullOrEmpty(result.Resolution))
						sb.AppendLine($"  Resolution: {result.Resolution}");

					// Embedded content
					if (!string.IsNullOrEmpty(result.IframeSrc))
						sb.AppendLine($"  Iframe: {result.IframeSrc}");
					if (!string.IsNullOrEmpty(result.AudioSrc))
						sb.AppendLine($"  Audio: {result.AudioSrc}");

					// Views
					if (result.Views.HasValue && result.Views.Value > 0)
						sb.AppendLine($"  Views: {result.Views.Value.ToString("N0", CultureInfo.InvariantCulture)}");

					// Torrent fields
					if (result.Seed > 0)
						sb.AppendLine($"  Seed: {result.Seed}");
					if (result.Leech > 0)
						sb.AppendLine($"  Leech: {result.Leech}");
					if (!string.IsNullOrEmpty(result.MagnetLink))
						sb.AppendLine($"  Magnet: {result.MagnetLink}");

					// Paper fields
					if (!string.IsNullOrEmpty(result.Doi))
						sb.AppendLine($"  DOI: {result.Doi}");
					if (result.Authors is { Count: > 0 })
						sb.AppendLine($"  Authors: {string.Join(", ", result.Authors)}");
					if (!string.IsNullOrEmpty(result.Journal))
						sb.AppendLine($"  Journal: {result.Journal}");
					if (result.Tags is { Count: > 0 })
						sb.AppendLine($"  Tags: {string.Join(", ", result.Tags)}");
					if (!string.IsNullOrEmpty(result.Comments))
						sb.AppendLine($"  Comments: {result.Comments}");
					if (!string.IsNullOrEmpty(result.PdfUrl))
						sb.AppendLine($"  PDF: {result.PdfUrl}");
					if (!string.IsNullOrEmpty(result.Number))
						sb.AppendLine($"  Number: {result.Number}");
					if (!string.IsNullOrEmpty(result.Pages))
						sb.AppendLine($"  Pages: {result.Pages}");
					if (!string.IsNullOrEmpty(result.Volume))
						sb.AppendLine($"  Volume: {result.Volume}");

					// Geo fields
					if (Math.Abs(result.Latitude) > 0.001 || Math.Abs(result.Longitude) > 0.001)
						sb.AppendLine($"  Location: {result.Latitude.ToString(CultureInfo.InvariantCulture)}, {result.Longitude.ToString(CultureInfo.InvariantCulture)}");

					// Score & Position
					if (result.Score > 0)
						sb.AppendLine($"  Score: {result.Score.ToString("F2", CultureInfo.InvariantCulture)}");
					if (result.Position > 0)
						sb.AppendLine($"  Position: {result.Position}");

					// Type & Category
					if (result.Type != SearchResultType.Default)
						sb.AppendLine($"  Type: {result.Type}");
					if (result.Category != SearchCategory.All)
						sb.AppendLine($"  Category: {result.Category}");

					sb.AppendLine();
				}

				var omitted = resultList.Results.Count - count;
				if (omitted > 0)
				{
					sb.AppendLine();
					sb.AppendLine($"*({omitted} more results omitted)*");
				}

				// Suggestions
				if (resultList.Suggestions.Count > 0)
				{
					sb.AppendLine("**Suggestions:** " + string.Join(", ", resultList.Suggestions.Take(5)));
					sb.AppendLine();
				}

				// Corrections
				if (resultList.Corrections.Count > 0)
				{
					sb.AppendLine("**Corrections:** " + string.Join(", ", resultList.Corrections.Take(5)));
					sb.AppendLine();
				}

				// Infoboxes
				if (resultList.Infoboxes.Count > 0)
				{
					sb.AppendLine("**Infoboxes:**");
					foreach (var info in resultList.Infoboxes.Take(3))
					{
						sb.AppendLine($"- **[{info.Title}]({info.Url})**");
						if (!string.IsNullOrEmpty(info.Content))
							sb.AppendLine($"  {info.Content.Truncate(500)}");
					}
					sb.AppendLine();
				}

				// Answers
				if (resultList.Answers.Count > 0)
				{
					sb.AppendLine("**Direct answers:**");
					foreach (var answer in resultList.Answers.Take(3))
					{
						sb.AppendLine($"- {answer.Answer}");
						if (!string.IsNullOrEmpty(answer.Url))
							sb.AppendLine($"  *Source: {answer.Url}*");
					}
					sb.AppendLine();
				}

				// Unresponsive engines
				// TODO: May be uncomment?
				/*if (resultList.UnresponsiveEngines.Count > 0)
				{
					sb.AppendLine($"*Note: some engines ({string.Join(", ", resultList.UnresponsiveEngines.Select(e => e.Engine))}) did not respond*");
				}*/

				// Fewer results than expected
				if (resultList.Results.Count < maxResults)
				{
					sb.AppendLine("*Note: fewer results than expected. Consider change the category (some categories have few number of engines and low quality for results, especially 'news' or 'it'), using more engines (at least 7-8), or using 'auto' language if needed.*");
				}

				ctx.Call.SetStatusTitle(Locale.Format("tool.status.web-search.results", query.MarkupEscape(), resultList.TotalResults ?? 0));
				ctx.Call.SetResult(sb.ToString().Trim());
				return ToolExecutionResult.Succeeded;
			}
			catch (Exception ex)
			{
				ctx.Call.SetStatusIcon(MaterialIconKind.SearchMinus);
				ctx.Call.SetResult($"Web search failed: {ex.Message}");
				return ToolExecutionResult.Failed;
			}
		}

		/// <summary>
		/// Validates the category and the engine names against the usable engines.
		/// </summary>
		/// <returns>A model-facing error message, or null when the request can be executed.</returns>
		private string? ValidateRequest(string? category, string[]? engines, out SearchCategory searchCategory)
			=> WebSearchRequestValidator.Validate(_searchManager, category, engines, out searchCategory);

		/// <summary>
		/// Builds a <see cref="SearchQuery"/> from tool parameters.
		/// </summary>
		private static SearchQuery BuildSearchQuery(
			string query, int page, string language, string timeRange, string safeSearch,
			SearchCategory category, string[]? engines, int maxResults)
		{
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
				Category = category,
				Language = language,
				TimeRange = parsedTimeRange,
				SafeSearch = safeSearchLevel,
				Engines = engines,
				MaxResults = maxResults,
				TimeoutSeconds = 5.0,
			};
		}
	}

	/// <summary>
	/// Extension methods for string truncation.
	/// </summary>
	internal static class StringExtensions
	{
		/// <summary>
		/// Truncates a string to the specified maximum length, appending "..." if truncated.
		/// </summary>
		public static string Truncate(this string value, int maxLength)
		{
			if (string.IsNullOrEmpty(value)) return value;
			return value.Length <= maxLength ? value : value[..maxLength] + "...";
		}
	}
}
