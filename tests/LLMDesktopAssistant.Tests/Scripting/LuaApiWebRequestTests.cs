using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Settings;
using LLMDesktopAssistant.Scripting.Lua.API;
using LLMDesktopAssistant.Utils.Web;

namespace LLMDesktopAssistant.Tests.Scripting;

/// <summary>
/// Drives the pure web helpers and the fetch-and-parse path through a real Lua state.
/// </summary>
public class LuaApiWebRequestTests
{
	[Fact]
	public async Task Parse_ExtractsTrimmedTextFromHtml()
	{
		var lua = CreateRuntime();

		var result = await lua.ExecuteAsync("""
			local r = web.parse("<h1> Title </h1><p>Intro</p>", "h1, p")
			return r.match_count, r.contents[1], r.contents[2], r.selector
			""");

		Assert.Equal(2, result[0].Number());
		Assert.Equal("Title", result[1].Str());
		Assert.Equal("Intro", result[2].Str());
		Assert.Equal("h1, p", result[3].Str());
	}

	[Fact]
	public async Task Parse_KeepsWhitespaceWhenTrimIsDisabled()
	{
		var lua = CreateRuntime();

		var result = await lua.ExecuteAsync("""
			local r = web.parse("<p> text </p>", "p", { trim = false })
			return r.contents[1]
			""");

		Assert.Equal(" text ", result[0].Str());
	}

	[Fact]
	public async Task Parse_ExtractsAttributesAndLeavesMissingOnesNil()
	{
		var lua = CreateRuntime();

		var result = await lua.ExecuteAsync("""
			local r = web.parse('<a href="one">A</a><a>B</a>', "a", { attribute = "href" })
			return r.match_count, r.attributes[1], r.attributes[2] == nil
			""");

		Assert.Equal(2, result[0].Number());
		Assert.Equal("one", result[1].Str());
		Assert.True(result[2].Bool());
	}

	[Fact]
	public async Task Parse_SkipsHtmlWhenIncludeHtmlIsFalse()
	{
		var lua = CreateRuntime();

		var result = await lua.ExecuteAsync("""
			local r = web.parse("<p>Hi</p>", "p", { include_html = false })
			return r.html == nil, r.contents[1]
			""");

		Assert.True(result[0].Bool());
		Assert.Equal("Hi", result[1].Str());
	}

	[Fact]
	public async Task Parse_TruncatesHtmlAtMaxHtml()
	{
		var lua = CreateRuntime();

		var result = await lua.ExecuteAsync("""
			local r = web.parse("<p>Hello world</p>", "p", { max_html = 4 })
			return r.html, r.html_truncated
			""");

		Assert.Equal("<p>H", result[0].Str());
		Assert.True(result[1].Bool());
	}

	[Fact]
	public async Task Parse_RejectsAnInvalidSelector()
	{
		var lua = CreateRuntime();

		var result = await lua.ExecuteAsync("""
			local ok, err = pcall(web.parse, "<p>Hi</p>", "p[")
			return ok, tostring(err)
			""");

		Assert.False(result[0].Bool());
		Assert.Contains("invalid CSS selector", result[1].Str(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task HtmlSanitize_StripsScriptsAndNoisySections()
	{
		var lua = CreateRuntime();

		var result = await lua.ExecuteAsync("""
			local html = "<html><body><nav>menu</nav><p onclick='x()'>Hi</p><script>alert(1)</script></body></html>"
			return web.html_sanitize(html)
			""");

		var sanitized = result[0].Str();
		Assert.Contains("Hi", sanitized);
		Assert.DoesNotContain("script", sanitized, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("onclick", sanitized, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("menu", sanitized);
	}

	[Fact]
	public async Task HtmlToMarkdown_ConvertsHeadingsAndEmphasis()
	{
		var lua = CreateRuntime();

		var result = await lua.ExecuteAsync("""
			return web.html_to_markdown("<h1>Title</h1><p>Hello <strong>world</strong></p>")
			""");

		var markdown = result[0].Str();
		Assert.Contains("# Title", markdown);
		Assert.Contains("**world**", markdown);
	}

	[Fact]
	public async Task FetchAndParse_FetchesHtmlAndAppliesOptions()
	{
		var fetcher = new FakeWebFetcher("<ul><li data-id='1'> One </li><li data-id='2'>Two</li></ul>");
		var lua = CreateRuntime(fetcher);

		var result = await lua.ExecuteAsync("""
			local r = await web.fetch_and_parse("https://example.com/list", "li", {
			  fetch_level = "browser",
			  attribute = "data-id"
			})
			return r.url, r.match_count, r.contents[1], r.attributes[1], r.attributes[2]
			""");

		Assert.Equal("https://example.com/list", result[0].Str());
		Assert.Equal(2, result[1].Number());
		Assert.Equal("One", result[2].Str());
		Assert.Equal("1", result[3].Str());
		Assert.Equal("2", result[4].Str());
		Assert.Equal(WebFetchLevel.Browser, fetcher.LastLevel);
	}

	[Fact]
	public async Task FetchAndParse_ErrorsOnHttpFailure()
	{
		var fetcher = new FakeWebFetcher("<p>Not found</p>", status: 404);
		var lua = CreateRuntime(fetcher);

		var result = await lua.ExecuteAsync("""
			local ok, err = await pcall_async(web.fetch_and_parse, "https://example.com", "p")
			return ok, tostring(err)
			""");

		Assert.False(result[0].Bool());
		Assert.Contains("HTTP 404", result[1].Str(), StringComparison.Ordinal);
	}

	private static LuaState CreateRuntime(IWebFetcher? fetcher = null)
	{
		var lua = new LuaState().LoadDefaultLibraries();
		var api = new LuaApiWebRequest(new FakeWorkingDirectory(), fetcher ?? new FakeWebFetcher("<p>Hi</p>"));
		var ns = new LuaTable();

		lua.Globals.Set("web", ns);
		api.Populate(lua.Globals, ns, null!);

		return lua;
	}

	private sealed class FakeWorkingDirectory : IWorkingDirectoryAccessService
	{
		public string CheckedAccessPath(string path, DirectoryAccessMode mode, out bool isAccessed)
		{
			isAccessed = true;
			return Path.GetFullPath(path);
		}

		public string GetWorkingDirectory() => Path.GetTempPath();
	}

	private sealed class FakeWebFetcher(string html, int? status = 200) : IWebFetcher
	{
		public WebFetchLevel MaxLevel => WebFetchLevel.StealthBrowser;

		public WebFetchLevel? LastLevel { get; private set; }

		public Task<FetchResult> FetchAsync(string url, WebFetchLevel minFetchLevel = WebFetchLevel.HttpClient,
			CancellationToken cancellationToken = default)
		{
			LastLevel = minFetchLevel;
			return Task.FromResult(new FetchResult(html, status, new Dictionary<string, string>()));
		}
	}
}
