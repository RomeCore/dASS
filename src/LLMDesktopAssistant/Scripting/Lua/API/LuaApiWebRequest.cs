using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Settings;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.StructuredValues.Converters;
using LLMDesktopAssistant.Utils;
using LLMDesktopAssistant.Utils.Web;
using LLMDesktopAssistant.Utils.Web.Streaming;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for HTTP/web operations: <c>web.request()</c>, <c>web.status()</c>, <c>web.fetch()</c>,
	/// <c>web.fetch_and_parse()</c>, <c>web.parse()</c>, <c>web.html_sanitize()</c>, <c>web.html_to_markdown()</c>
	/// and <c>web.download()</c>.
	/// Registered in the global <c>web</c> namespace alongside <c>web.search()</c>.
	/// </summary>
	[LuaApi(chatScoped: true)]
	public class LuaApiWebRequest(IWorkingDirectoryAccessService fileAccess, IWebFetcher webFetcher) : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "web";

		/// <inheritdoc/>
		public override string Description => "Sends HTTP requests and works with the response body: fetching pages, checking status, parsing and sanitizing HTML, converting HTML to Markdown and downloading files.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.web");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.web.description");

		/// <inheritdoc />
		public override string? Namespace => "web";

		/// <inheritdoc />
		public override string? Manuals => """
			--- web - web request, fetch, parse, sanitize, convert and download API

			Provides HTTP requests, content fetching, website status checking, HTML parsing
			with CSS selectors, HTML sanitization, HTML -> Markdown conversion and file downloads.

			NETWORK FUNCTIONS (async):

			--- async web.request(method, url, [params])
			  Performs an HTTP request with the specified method and URL.
			  Returns structured response data.

			  Parameters:
			    - method: string - HTTP method token, e.g. "GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS".
			      Any valid HTTP token is accepted.
			    - url: string - The request URL
			    - params: table (optional) - Additional parameters:
			      - use_pure_client: boolean (default: false) - If true, use http client without additional headers
			      - headers: table (optional) - Custom headers as key-value pairs; content headers such as
			        "Content-Type" are applied to the request body when `content` is present
			      - content: string or table (optional) - Request body, if table it's serialized to JSON
			        (empty tables are serialized as objects by default, use table.empty_array() for arrays)
			      - content_type: string (default: "application/json") - Content-Type header
			      - timeout: number (optional) - Request timeout in seconds (default: $TIMEOUT$;
			        0 or negative disables the timeout)
			      - stream: table (optional) - Decode the response as it arrives, see STREAMING

			  Returns: table with:
			    - status_code: number - HTTP status code (e.g. 200)
			    - status_description: string - Status description (e.g. "OK")
			    - headers: table - Response headers as key-value pairs; lookups are case-insensitive,
			      so response.headers["content-type"] and response.headers["Content-Type"] both work
			    - content_length: number - Length of the response content in bytes
			    - content: string - Response body; ABSENT when the request was streamed
			    - content_type: string - Response body type

			  STREAMING:
			    Pass params.stream to have the response decoded on arrival instead of buffered.
			    The call returns when the stream ends, the handler stops it, or it fails.

			      stream = {
			        mode = "sse",                 -- "sse" | "jsonl" | "raw-lines" (required)
			        on_event = function(e) end,   -- required; return false to stop the stream
			        comments = false,             -- "sse" only: emit comment lines as events
			        json = false,                 -- "sse" only: parse each data payload as JSON
			        on_error = "report",          -- "ignore" | "report" | "abort"
			        idle_timeout = 60,            -- seconds without a line before failing; 0 disables
			      }

			    Every event is a table; its fields depend on the mode:
			      sse:            { index, line, event, id, data }
			      sse comment:    { index, line, comment }   -- event is ABSENT, not "COMMENT"
			      jsonl:          { index, line, data }      -- data is already decoded
			      raw_lines:      { index, line, data }      -- data is the raw line
			      decode failure: { index, line, error }     -- data is absent

			    `index` counts emitted events, not lines. `line` is the raw text the event was built from.
			    Return false from the handler to stop: the call then returns normally with
			    stream.stopped = "handler". Any other return value keeps the stream going.

			    A stream has no total timeout by default, but params.timeout still applies when given.
			    A non-2xx response is NOT streamed: its body is returned whole in `content` and the
			    handler is never called, so an error payload is never mistaken for an empty stream.

			  Returns (when streamed): the same table without `content`, plus:
			    - stream.events: number - events delivered to the handler
			    - stream.bytes: number - bytes read from the network
			    - stream.stopped: string - "eof" or "handler"
			    - stream.first_event_ms: number - time to the first event (absent if none arrived)

			--- async web.status(url, [timeout])
			  Checks if a website is accessible and returns detailed status info.

			  Parameters:
			    - url: string - URL to check
			    - timeout: number (optional, default: $TIMEOUT$) - Timeout in seconds;
			      0 or negative disables the timeout

			  Returns: table with:
			    - url: string - the checked URL
			    - status_code: number - HTTP status code
			    - status_description: string - Status description
			    - is_accessible: boolean - Whether the site is reachable
			    - response_time_ms: number - Response time in milliseconds
			    - content_type: string or nil - Content-Type header
			    - content_length: number or nil - Content-Length header
			    - server: string or nil - Server header

			--- async web.fetch(url, [content_type], [fetch_level])
			  Fetches a web page and converts it to the specified content type.
			  The fetch level escalates automatically when the page denies access.

			  Parameters:
			    - url: string - URL to fetch
			    - content_type: string (default: "markdown") - "html", "sanitized-html", or "markdown"
			    - fetch_level: string (default: "http-client") - "http-client", "browser", or "stealth-browser"

			  Returns: table with:
			    - url: string - the fetched URL
			    - content_type: string - the actual content type returned
			    - content_length: number - total length of fetched content in bytes
			    - content: string - the converted content

			--- async web.fetch_and_parse(url, selector, [options])
			  Fetches a web page as HTML and parses the elements matching a CSS selector.
			  The fetch level escalates automatically when the page denies access.

			  Parameters:
			    - url: string - URL to fetch HTML from
			    - selector: string - CSS selector (e.g. "h1", ".content", "#main > p")
			    - options: table (optional):
			      - fetch_level: string (default: "http-client") - "http-client", "browser", or "stealth-browser"
			      - trim: boolean (default: true) - trim whitespace around each match's text
			      - include_html: boolean (default: true) - build and return the `html` field
			      - max_html: number (default: 0) - cut the combined `html` to this many characters (0 = unlimited)
			      - attribute: string (optional) - extract this attribute from every match into `attributes`

			  Returns: table with:
			    - url: string - the fetched URL
			    - selector: string - the CSS selector used
			    - match_count: number - number of matched elements
			    - contents: array of strings - text content of each matched element
			    - html: string - combined outer HTML of matched elements (absent when include_html = false)
			    - html_truncated: boolean - present and true only when max_html cut the html field
			    - attributes: array - attribute values per match when options.attribute is set (nil for missing)

			--- async web.download(url, save_path, [options])
			  Downloads a file from a URL and saves it to the local filesystem. The body is written
			  to a temporary "<save_path>.part" file and moved into place only after the download
			  completes; a failed or cancelled download leaves no partial file behind.

			  Parameters:
			    - url: string - URL of the file to download
			    - save_path: string - Path to save the file (relative to the working directory)
			    - options: table (optional):
			      - headers: table (optional) - Custom headers as key-value pairs
			      - timeout: number (optional) - Total download timeout in seconds; 0 or omitted = no limit

			  Returns: table with:
			    - url: string - source URL
			    - file_size: number - downloaded file size in bytes
			    - status_code: number - HTTP status code
			    - success: boolean - whether the download succeeded

			PURE FUNCTIONS (synchronous, no network):

			--- web.parse(html, selector, [options])
			  Parses HTML text and returns the elements matching a CSS selector.
			  This is a pure function: pass it any HTML string (from web.request, web.fetch,
			  fs.read, etc.). To download a page first, use web.fetch_and_parse or web.fetch.

			  Parameters:
			    - html: string - HTML document or fragment
			    - selector: string - CSS selector (e.g. "h1", ".content", "#main > p")
			    - options: table (optional):
			      - trim: boolean (default: true) - trim whitespace around each match's text
			      - include_html: boolean (default: true) - build and return the `html` field
			      - max_html: number (default: 0) - cut the combined `html` to this many characters (0 = unlimited)
			      - attribute: string (optional) - extract this attribute from every match into `attributes`

			  Returns: table with:
			    - selector: string - the CSS selector used
			    - match_count: number - number of matched elements
			    - contents: array of strings - text content of each matched element
			    - html: string - combined outer HTML of matched elements (absent when include_html = false)
			    - html_truncated: boolean - present and true only when max_html cut the html field
			    - attributes: array - attribute values per match when options.attribute is set (nil for missing)

			  An invalid selector raises an error; malformed HTML is repaired by the parser.

			--- web.html_sanitize(html)
			  Cleans HTML so it is safe to pass to a model: removes dangerous elements,
			  attributes and URL schemes, hidden content, comments and noisy sections
			  (nav, footer, header, noscript).

			  Parameters:
			    - html: string - HTML document or fragment

			  Returns:
			    - string - sanitized HTML

			--- web.html_to_markdown(html)
			  Converts HTML to GitHub-flavored Markdown.

			  Parameters:
			    - html: string - HTML document or fragment

			  Returns:
			    - string - Markdown text

			EXAMPLES:

			  -- Fetch a page as Markdown
			  local r = await web.fetch("https://example.com")
			  print(r.content)

			  -- Fetch as raw HTML
			  local r = await web.fetch("https://example.com", "html")
			  print(r.content)

			  -- Fetch with a headless browser
			  local r = await web.fetch("https://example.com", "markdown", "browser")
			  print(r.content)

			  -- Check website status
			  local s = await web.status("https://google.com")
			  print(s.status_code, s.response_time_ms)

			  -- Fetch and parse specific elements
			  local r = await web.fetch_and_parse("https://news.ycombinator.com", "a.storylink")
			  for _, title in ipairs(r.contents) do
			    print(title)
			  end

			  -- Fetch and parse links via an attribute
			  local links = await web.fetch_and_parse("https://example.com", "a", { attribute = "href" })
			  for i = 1, links.match_count do
			    print(links.attributes[i])
			  end

			  -- Parse HTML already in hand (no network, no await)
			  local r = web.parse("<h1>Title</h1><p class='lead'>Intro</p>", "h1, .lead", { include_html = false })
			  print(r.match_count, table.concat(r.contents, "\n"))

			  -- Sanitize and convert HTML without network access
			  local clean = web.html_sanitize(dirty_html)
			  local md = web.html_to_markdown(clean)
			  print(md)

			  -- Download a file
			  local r = await web.download("https://example.com/image.png", "downloaded_image.png")
			  print("Saved", r.file_size, "bytes, status", r.status_code)

			  -- Request with custom headers
			  local r = await web.request("POST", "https://api.example.com/data", {
			    headers = { ["Authorization"] = "Bearer token" },
			    content = { key = "value" },
			    content_type = "application/json"
			  })
			  print(r.status_code, r.content)

			  -- Stream Server-Sent Events from an LLM endpoint
			  local chunks = {}
			  local r = await web.request("POST", "https://api.example.com/v1/chat", {
			    headers = { ["Authorization"] = "Bearer token", ["Accept"] = "text/event-stream" },
			    content = { model = "m", stream = true, messages = table.empty_array(), options = {} },
			    timeout = 0,
			    stream = {
			      mode = "sse",
			      json = true,
			      on_event = function(e)
			        if e.error then return false end            -- e.g. the [DONE] sentinel
			        table.insert(chunks, e.data.choices[1].delta.content or "")
			      end
			    }
			  })
			  print(table.concat(chunks), r.stream.events, r.stream.first_event_ms)

			  -- JSONL progress from a long job; the last line stops the stream
			  await web.request("POST", url, {
			    content = payload,
			    timeout = 0,
			    stream = {
			      mode = "jsonl",
			      on_event = function(e)
			        dass.log.info(string.format("progress %d%%", e.data.progress))
			        return e.data.progress < 100
			      end
			    }
			  })
			""".Replace("$TIMEOUT$", DefaultTimeout.ToString());

		public const int DefaultTimeout = 30;
		private const int StreamIdleTimeoutSeconds = 60;

		private static readonly HtmlParser _htmlParser = new();
		private static readonly HttpClient _httpClient = CreateClient(addHeaders: true);
		private static readonly HttpClient _pureHttpClient = CreateClient(addHeaders: false);

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["request"] = new LuaCallbackFunction(RequestAsync);
			ns["status"] = new LuaCallbackFunction(StatusAsync);
			ns["fetch"] = new LuaCallbackFunction(FetchAsync);
			ns["fetch_and_parse"] = new LuaCallbackFunction(FetchAndParseAsync);
			ns["parse"] = new LuaCallbackFunction(Parse);
			ns["html_sanitize"] = new LuaCallbackFunction(HtmlSanitize);
			ns["html_to_markdown"] = new LuaCallbackFunction(HtmlToMarkdown);
			ns["download"] = new LuaCallbackFunction(DownloadAsync);
			return null;
		}

		private async Task<LuaValue[]> RequestAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "web.request", "method", "url", "[options]");
			var method = args.Require<string>(0);
			var url = args.Require<string>(1);
			var opts = args.OptionalOptions(2);

			string? content = null;
			string contentType = "application/json";
			Dictionary<string, string>? headers = null;
			bool usePureClient = false;
			var timeoutSpecified = false;
			double? timeout = DefaultTimeout;
			StreamRequest? stream = null;

			if (opts is { } options)
			{
				usePureClient = options.Optional("use_pure_client", false);

				var contentValue = options.Get("content");
				if (contentValue.Type == LuaType.String)
					content = contentValue.AsStringUnsafe();
				else if (contentValue.Type == LuaType.Table)
				{
					var jsonNode = contentValue.ToConstNodeValue(tolerant: true).ToJsonNode();
					content = jsonNode?.ToJsonString() ?? "{}";
				}
				else if (!contentValue.IsNil)
					throw options.Error($"'content' must be a string or a table, got {contentValue.TypeName}.");

				contentType = options.Optional("content_type", contentType);
				headers = ReadHeaders(options);

				if (options.Optional<double>("timeout") is { } to)
				{
					timeoutSpecified = true;
					timeout = to <= 0 ? null : to;
				}

				if (options.Optional<LuaTable>("stream") is { } streamTable)
					stream = ParseStreamRequest(streamTable, options.Call);
			}

			// A stream is supposed to outlive the buffered default: the idle deadline is what notices a dead one.
			if (stream is not null && !timeoutSpecified)
				timeout = null;

			try
			{
				var httpMethod = ParseHttpMethod(method, args);
				using var request = new HttpRequestMessage(httpMethod, url);

				if (!string.IsNullOrEmpty(content))
				{
					request.Content = new StringContent(content, Encoding.UTF8);
					request.Content.Headers.ContentType = ParseMediaType(contentType, "web.request");
				}

				ApplyHeaders(request, headers, "web.request");

				var client = usePureClient ? _pureHttpClient : _httpClient;

				if (stream is not null)
					return await RequestStreamAsync(ctx, request, client, timeout, stream);

				using var cts = CreateRequestTimeout(ctx.CancellationToken, timeout);
				using var response = await client.SendAsync(request, cts.Token);
				var responseContent = await response.Content.ReadAsStringAsync(cts.Token);

				return [BuildResponseTable(response, responseContent)];
			}
			catch (LuaRuntimeException) { throw; }
			catch (OperationCanceledException) when (ctx.CancellationToken.IsCancellationRequested) { throw; }
			catch (TimeoutException ex)
			{
				throw new LuaRuntimeException($"web.request(): stream stalled, {ex.Message}");
			}
			catch (OperationCanceledException)
			{
				throw new LuaRuntimeException($"web.request(): timed out after {timeout?.ToString() ?? "?"}s");
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"HTTP request failed: {ex.Message}");
			}
		}

		/// <summary>
		/// Sends a request whose response is decoded as a stream and delivered to a Lua handler event by event.
		/// </summary>
		/// <remarks>
		/// A non-success response is an error payload rather than an event stream, so it is buffered and read
		/// whole: running an SSE decoder over a JSON error body would turn the error into zero events.
		/// </remarks>
		private async Task<LuaValue[]> RequestStreamAsync(LuaCallingContext ctx, HttpRequestMessage request,
			HttpClient client, double? timeout, StreamRequest stream)
		{
			using var cts = CreateRequestTimeout(ctx.CancellationToken, timeout);
			var stopwatch = Stopwatch.StartNew();

			using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token);

			if (!response.IsSuccessStatusCode)
			{
				var errorBody = await response.Content.ReadAsStringAsync(cts.Token);
				return [BuildResponseTable(response, errorBody)];
			}

			var counter = new CountingStream(await response.Content.ReadAsStreamAsync(cts.Token));
			using var reader = new StreamReader(counter, Encoding.UTF8);

			var events = 0;
			double? firstEventMs = null;
			var stopped = "eof";

			await foreach (var item in StreamEventReader.ReadAsync(reader, stream.Options, cts.Token))
			{
				events++;
				firstEventMs ??= stopwatch.Elapsed.TotalMilliseconds;

				var returned = await ctx.CallAsync(stream.Handler, ToEventTable(item));
				if (returned.Length > 0 && returned[0].Type == LuaType.Boolean && !returned[0].AsBooleanUnsafe())
				{
					stopped = "handler";
					break;
				}
			}

			var result = BuildResponseTable(response, null);
			var streamTable = new LuaTable();
			streamTable["events"] = new LuaValue(events);
			streamTable["bytes"] = new LuaValue(counter.BytesRead);
			streamTable["stopped"] = new LuaValue(stopped);

			if (firstEventMs is { } first)
				streamTable["first_event_ms"] = new LuaValue(Math.Round(first, 2));

			result["stream"] = streamTable;
			return [result];
		}

		/// <summary>
		/// Reads the <c>stream</c> option table and validates it before a single byte is sent.
		/// </summary>
		private static StreamRequest ParseStreamRequest(LuaTable table, string call)
		{
			var options = new LuaApiOptions(call, table, "stream");

			var handlerValue = options.Get("on_event");
			if (handlerValue.Type != LuaType.Function)
				throw options.Error("'on_event' must be a function.");

			var modeValue = options.Require<string>("mode");
			var mode = modeValue switch
			{
				"sse" => StreamMode.Sse,
				"jsonl" => StreamMode.JsonLines,
				"raw-lines" => StreamMode.RawLines,
				_ => throw options.Error(
					$"unknown mode '{modeValue}'. Supported: \"sse\", \"jsonl\", \"raw-lines\".")
			};

			var policy = StreamParseErrorPolicy.Report;
			if (options.Optional<string>("on_error") is { } policyValue)
			{
				policy = policyValue switch
				{
					"ignore" => StreamParseErrorPolicy.Ignore,
					"report" => StreamParseErrorPolicy.Report,
					"abort" => StreamParseErrorPolicy.Abort,
					_ => throw options.Error(
						$"unknown on_error '{policyValue}'. Supported: \"ignore\", \"report\", \"abort\".")
				};
			}

			TimeSpan? idleTimeout = TimeSpan.FromSeconds(StreamIdleTimeoutSeconds);
			if (options.Optional<double>("idle_timeout") is { } idleValue)
				idleTimeout = idleValue <= 0 ? null : TimeSpan.FromSeconds(idleValue);

			return new StreamRequest(handlerValue.AsFunctionUnsafe(), new StreamReadOptions
			{
				Mode = mode,
				Comments = options.Optional("comments", false),
				ParseJson = options.Optional("json", false),
				OnError = policy,
				IdleTimeout = idleTimeout
			});
		}

		/// <summary>
		/// Converts a decoded stream item into the table a Lua handler receives.
		/// </summary>
		private static LuaTable ToEventTable(StreamEvent item)
		{
			var table = new LuaTable
			{
				["index"] = new LuaValue(item.Index)
			};

			if (item.Line is not null)
				table["line"] = new LuaValue(item.Line);
			if (item.Event is not null)
				table["event"] = new LuaValue(item.Event);
			if (item.Id is not null)
				table["id"] = new LuaValue(item.Id);
			if (item.Comment is not null)
				table["comment"] = new LuaValue(item.Comment);
			if (item.Error is not null)
				table["error"] = new LuaValue(item.Error);

			if (item.IsJsonDecoded)
				table["data"] = item.Json?.ToConstNodeValue().ToLuaValue() ?? LuaValue.Nil;
			else if (item.Data is not null)
				table["data"] = new LuaValue(item.Data);

			return table;
		}

		/// <summary>
		/// Builds the response table shared by every request flavour, omitting <c>content</c> when the body
		/// was streamed instead of buffered.
		/// </summary>
		private static LuaTable BuildResponseTable(HttpResponseMessage response, string? content)
		{
			var result = new LuaTable
			{
				["status_code"] = new LuaValue((int)response.StatusCode),
				["status_description"] = new LuaValue(response.StatusCode.ToString())
			};

			result["headers"] = BuildHeadersTable(response);

			result["content_length"] = content is null
				? new LuaValue(response.Content.Headers.ContentLength ?? -1)
				: new LuaValue(Encoding.UTF8.GetByteCount(content));

			if (content is not null)
				result["content"] = new LuaValue(content);

			result["content_type"] = new LuaValue(response.Content.Headers.ContentType?.ToString() ?? string.Empty);

			return result;
		}

		/// <summary>
		/// Builds a Lua table of response headers with case-insensitive string lookups through a metatable,
		/// while <c>pairs()</c> still yields each header once under its original name.
		/// </summary>
		private static LuaTable BuildHeadersTable(HttpResponseMessage response)
		{
			var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (var header in response.Headers)
				headers[header.Key] = string.Join(", ", header.Value);
			foreach (var header in response.Content.Headers)
				headers[header.Key] = string.Join(", ", header.Value);

			var table = new LuaTable();
			foreach (var (name, value) in headers)
				table[name] = new LuaValue(value);

			if (headers.Count > 0)
			{
				var metatable = new LuaTable();
				metatable.Set(LuaMetatableEvent.Index, new LuaCallbackFunction((_, callArgs) =>
				{
					if (callArgs.Length > 1 && callArgs[1].Type == LuaType.String
						&& headers.TryGetValue(callArgs[1].AsStringUnsafe(), out var value))
						return [new LuaValue(value)];

					return [LuaValue.Nil];
				}));
				table.Metatable = metatable;
			}

			return table;
		}

		/// <summary>
		/// Applies user-supplied headers to the request, routing content headers to the body when one exists.
		/// </summary>
		private static void ApplyHeaders(HttpRequestMessage request, Dictionary<string, string>? headers, string call)
		{
			if (headers is null)
				return;

			foreach (var (name, value) in headers)
			{
				if (string.Equals(name, "Content-Type", StringComparison.OrdinalIgnoreCase) && request.Content is not null)
				{
					if (!MediaTypeHeaderValue.TryParse(value, out var mediaType))
						throw new LuaRuntimeException($"{call}: invalid Content-Type header '{value}'.");

					request.Content.Headers.ContentType = mediaType;
					continue;
				}

				if (request.Headers.TryAddWithoutValidation(name, value))
					continue;

				if (request.Content?.Headers.TryAddWithoutValidation(name, value) == true)
					continue;

				throw new LuaRuntimeException($"{call}: header '{name}' does not apply to a request without a body.");
			}
		}

		/// <summary>
		/// Reads the optional <c>headers</c> option table into a case-insensitive dictionary.
		/// </summary>
		private static Dictionary<string, string>? ReadHeaders(LuaApiOptions options)
		{
			if (options.Optional<LuaTable>("headers") is not { } headerTable)
				return null;

			var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (var entry in headerTable.Entries)
			{
				if (entry.Key.Type == LuaType.String && entry.Value.TryRead(out string value))
					headers[entry.Key.AsStringUnsafe()] = value;
			}

			return headers;
		}

		/// <summary>
		/// Reads and validates an HTTP method token (RFC 7230 tchar) instead of a fixed verb list.
		/// </summary>
		private static HttpMethod ParseHttpMethod(string method, LuaApiArgs args)
		{
			if (!IsHttpToken(method))
				throw args.Error($"invalid HTTP method '{method}'.");

			return new HttpMethod(method.ToUpperInvariant());
		}

		private static bool IsHttpToken(string text)
		{
			if (text.Length == 0)
				return false;

			foreach (var ch in text)
			{
				if (!(char.IsAsciiLetterOrDigit(ch) || ch is '!' or '#' or '$' or '%' or '&' or '\'' or '*'
					or '+' or '-' or '.' or '^' or '_' or '`' or '|' or '~'))
					return false;
			}

			return true;
		}

		private static MediaTypeHeaderValue ParseMediaType(string contentType, string call)
		{
			if (MediaTypeHeaderValue.TryParse(contentType, out var mediaType))
				return mediaType;

			throw new LuaRuntimeException($"{call}: invalid content_type '{contentType}'.");
		}

		/// <summary>
		/// Creates the per-request deadline instead of creating an <see cref="HttpClient"/> per request.
		/// </summary>
		private static CancellationTokenSource CreateRequestTimeout(CancellationToken cancellationToken, double? timeoutSeconds)
		{
			var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			if (timeoutSeconds is { } seconds)
				source.CancelAfter(TimeSpan.FromSeconds(seconds));

			return source;
		}

		/// <summary>
		/// Converts fetched HTML into one of the supported content types.
		/// </summary>
		private static string ConvertHtml(string html, string contentType) => contentType switch
		{
			"sanitized-html" => HtmlSanitizer.Sanitize(html),
			"markdown" => HtmlToMarkdownConverter.Convert(html),
			_ => html
		};

		/// <summary>
		/// Parses HTML and builds the result table shared by <c>web.parse</c> and <c>web.fetch_and_parse</c>.
		/// </summary>
		private static LuaTable ParseHtml(string html, string selector, HtmlParseOptions options,
			Func<string, LuaRuntimeException> error)
		{
			IDocument document;
			try
			{
				document = _htmlParser.ParseDocument(html);
			}
			catch (Exception ex)
			{
				throw error($"could not parse HTML: {ex.Message}");
			}

			IElement[] elements;
			try
			{
				elements = [.. document.QuerySelectorAll(selector)];
			}
			catch (Exception ex)
			{
				throw error($"invalid CSS selector '{selector}': {ex.Message}");
			}

			var result = new LuaTable();
			result["selector"] = new LuaValue(selector);
			result["match_count"] = new LuaValue(elements.Length);

			var contents = new LuaTable();
			var attributes = new LuaTable();
			var attributeName = options.Attribute;
			var outerHtml = new List<string>(elements.Length);
			var index = 1;
			foreach (var element in elements)
			{
				var text = element.TextContent;
				contents[index] = new LuaValue(options.Trim ? text.Trim() : text);

				if (attributeName is not null && element.GetAttribute(attributeName) is { } attributeValue)
					attributes[index] = new LuaValue(attributeValue);

				if (options.IncludeHtml)
					outerHtml.Add(element.OuterHtml);

				index++;
			}

			result["contents"] = contents;
			if (attributeName is not null)
				result["attributes"] = attributes;

			if (options.IncludeHtml)
			{
				var combined = string.Join("\n\n", outerHtml);
				if (options.MaxHtml > 0 && combined.Length > options.MaxHtml)
				{
					combined = combined[..options.MaxHtml];
					result["html_truncated"] = LuaValue.True;
				}

				result["html"] = new LuaValue(combined);
			}

			return result;
		}

		private static HtmlParseOptions ReadParseOptions(LuaApiOptions options)
		{
			var trim = options.Optional("trim", true);
			var includeHtml = options.Optional("include_html", true);
			var maxHtml = options.Optional("max_html", 0);
			if (maxHtml < 0)
				throw options.Error("'max_html' must be zero or positive.");

			return new HtmlParseOptions(trim, includeHtml, maxHtml, options.Optional<string>("attribute"));
		}

		private static WebFetchLevel ReadFetchLevelOption(LuaApiOptions options)
		{
			var raw = options.Optional<string>("fetch_level", "http-client");
			if (TryParseFetchLevel(raw, out var level))
				return level;

			throw options.Error($"unknown fetch_level '{raw}'. Supported: \"http-client\", \"browser\", \"stealth-browser\".");
		}

		/// <summary>
		/// A validated streaming request: the handler and the decoder settings.
		/// </summary>
		private sealed record StreamRequest(LuaFunction Handler, StreamReadOptions Options);

		/// <summary>
		/// The options of a pure HTML parse: what to build and how to shape the output.
		/// </summary>
		private sealed record HtmlParseOptions(bool Trim = true, bool IncludeHtml = true, int MaxHtml = 0, string? Attribute = null);

		private async Task<LuaValue[]> StatusAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "web.status", "url", "[timeout]");
			var url = args.Require<string>(0);
			var rawTimeout = args.Optional(1, (double)DefaultTimeout);
			double? timeout = rawTimeout <= 0 ? null : rawTimeout;
			var stopwatch = Stopwatch.StartNew();

			try
			{
				using var cts = CreateRequestTimeout(ctx.CancellationToken, timeout);
				using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token);
				stopwatch.Stop();

				var contentType = response.Content.Headers.ContentType?.ToString();
				var contentLength = response.Content.Headers.ContentLength;
				var server = response.Headers.Server?.ToString();

				var result = new LuaTable();
				result["url"] = new LuaValue(url);
				result["status_code"] = new LuaValue((int)response.StatusCode);
				result["status_description"] = new LuaValue(response.StatusCode.ToString());
				result["is_accessible"] = LuaValue.FromBoolean(response.IsSuccessStatusCode);
				result["response_time_ms"] = new LuaValue(Math.Round(stopwatch.Elapsed.TotalMilliseconds, 2));
				result["content_type"] = contentType is null ? LuaValue.Nil : new LuaValue(contentType);
				result["content_length"] = contentLength is null ? LuaValue.Nil : new LuaValue(contentLength.Value);
				result["server"] = string.IsNullOrEmpty(server) ? LuaValue.Nil : new LuaValue(server);
				return [result];
			}
			catch (LuaRuntimeException) { throw; }
			catch (OperationCanceledException) when (ctx.CancellationToken.IsCancellationRequested) { throw; }
			catch (OperationCanceledException)
			{
				var result = new LuaTable();
				result["url"] = new LuaValue(url);
				result["status_code"] = new LuaValue(0);
				result["status_description"] = new LuaValue("Timeout");
				result["is_accessible"] = LuaValue.False;
				result["response_time_ms"] = new LuaValue(Math.Round(stopwatch.Elapsed.TotalMilliseconds, 2));
				result["content_type"] = LuaValue.Nil;
				result["content_length"] = LuaValue.Nil;
				result["server"] = LuaValue.Nil;
				return [result];
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"Website status check failed: {ex.Message}");
			}
		}

		private async Task<LuaValue[]> FetchAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "web.fetch", "url", "[content_type]", "[fetch_level]");
			var url = args.Require<string>(0);
			var contentType = args.Optional(1, "markdown");
			if (contentType is not ("html" or "sanitized-html" or "markdown"))
				throw args.Error($"argument 2 (content_type) must be \"html\", \"sanitized-html\" or \"markdown\", got \"{contentType}\".");

			var fetchLevel = ParseFetchLevel(args, 2);

			try
			{
				var fetchResult = await webFetcher.FetchAsync(url, fetchLevel, ctx.CancellationToken);
				if (fetchResult.HttpStatus is >= 400)
					throw new HttpRequestException($"HTTP {fetchResult.HttpStatus} loading {url}.");

				var content = ConvertHtml(fetchResult.Html, contentType);

				var result = new LuaTable();
				result["url"] = new LuaValue(url);
				result["content_type"] = new LuaValue(contentType);
				result["content_length"] = new LuaValue(Encoding.UTF8.GetByteCount(content));
				result["content"] = new LuaValue(content);

				return [result];
			}
			catch (LuaRuntimeException) { throw; }
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"Web fetch failed: {ex.Message}");
			}
		}

		private async Task<LuaValue[]> FetchAndParseAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "web.fetch_and_parse", "url", "selector", "[options]");
			var url = args.Require<string>(0);
			var selector = args.Require<string>(1);
			var opts = args.OptionalOptions(2);

			var fetchLevel = WebFetchLevel.HttpClient;
			var parseOptions = new HtmlParseOptions();
			if (opts is { } options)
			{
				fetchLevel = ReadFetchLevelOption(options);
				parseOptions = ReadParseOptions(options);
			}

			try
			{
				var fetchResult = await webFetcher.FetchAsync(url, fetchLevel, ctx.CancellationToken);
				if (fetchResult.HttpStatus is >= 400)
					throw new HttpRequestException($"HTTP {fetchResult.HttpStatus} loading {url}.");

				var result = ParseHtml(fetchResult.Html, selector, parseOptions, args.Error);
				result["url"] = new LuaValue(url);
				return [result];
			}
			catch (LuaRuntimeException) { throw; }
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"web.fetch_and_parse(): {ex.Message}");
			}
		}

		/// <summary>
		/// Pure parser: turns an HTML string into matched elements, without touching the network.
		/// </summary>
		private static LuaValue[] Parse(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "web.parse", "html", "selector", "[options]");
			var html = args.Require<string>(0);
			var selector = args.Require<string>(1);
			var opts = args.OptionalOptions(2);

			var parseOptions = opts is { } options ? ReadParseOptions(options) : new HtmlParseOptions();
			return [ParseHtml(html, selector, parseOptions, args.Error)];
		}

		/// <summary>
		/// Pure sanitizer: strips dangerous and noisy markup from an HTML string.
		/// </summary>
		private static LuaValue[] HtmlSanitize(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "web.html_sanitize", "html");
			var html = args.Require<string>(0);

			try
			{
				return [new LuaValue(HtmlSanitizer.Sanitize(html))];
			}
			catch (Exception ex)
			{
				throw args.Error($"sanitization failed: {ex.Message}");
			}
		}

		/// <summary>
		/// Pure converter: turns an HTML string into GitHub-flavored Markdown.
		/// </summary>
		private static LuaValue[] HtmlToMarkdown(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "web.html_to_markdown", "html");
			var html = args.Require<string>(0);

			try
			{
				return [new LuaValue(HtmlToMarkdownConverter.Convert(html))];
			}
			catch (Exception ex)
			{
				throw args.Error($"conversion failed: {ex.Message}");
			}
		}

		private async Task<LuaValue[]> DownloadAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "web.download", "url", "save_path", "[options]");
			var url = args.Require<string>(0);
			var savePath = args.Require<string>(1);
			var opts = args.OptionalOptions(2);

			Dictionary<string, string>? headers = null;
			double? timeout = null;
			if (opts is { } options)
			{
				headers = ReadHeaders(options);
				if (options.Optional<double>("timeout") is { } to)
					timeout = to <= 0 ? null : to;
			}

			try
			{
				var fullSavePath = fileAccess.GetFullPath(savePath);
				var partPath = fullSavePath + ".part";

				using var request = new HttpRequestMessage(HttpMethod.Get, url);
				ApplyHeaders(request, headers, "web.download");

				using var cts = CreateRequestTimeout(ctx.CancellationToken, timeout);
				using var response = await _httpClient.SendAsync(request,
					HttpCompletionOption.ResponseHeadersRead, cts.Token);

				var result = new LuaTable();
				result["url"] = new LuaValue(url);
				result["status_code"] = new LuaValue((int)response.StatusCode);

				if (!response.IsSuccessStatusCode)
				{
					result["file_size"] = new LuaValue(0);
					result["success"] = LuaValue.False;
					return [result];
				}

				var dir = Path.GetDirectoryName(fullSavePath);
				if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
					Directory.CreateDirectory(dir);

				long fileSize;
				try
				{
					using var downloadStream = await response.Content.ReadAsStreamAsync(cts.Token);
					using (var fileStream = File.Create(partPath))
					{
						await downloadStream.CopyToAsync(fileStream, cts.Token);
						await fileStream.FlushAsync(cts.Token);
						fileSize = fileStream.Length;
					}

					File.Move(partPath, fullSavePath, overwrite: true);
				}
				catch
				{
					TryDelete(partPath);
					throw;
				}

				result["file_size"] = new LuaValue(fileSize);
				result["success"] = LuaValue.True;

				return [result];
			}
			catch (LuaRuntimeException) { throw; }
			catch (OperationCanceledException) when (ctx.CancellationToken.IsCancellationRequested) { throw; }
			catch (OperationCanceledException)
			{
				throw new LuaRuntimeException($"web.download: timed out after {timeout?.ToString() ?? "?"}s");
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"File download failed: {ex.Message}");
			}
		}

		private static void TryDelete(string path)
		{
			try
			{
				File.Delete(path);
			}
			catch (IOException) { }
			catch (UnauthorizedAccessException) { }
		}

		private static WebFetchLevel ParseFetchLevel(LuaApiArgs args, int index)
		{
			if (args[index].Type != LuaType.String)
				return WebFetchLevel.HttpClient;

			var raw = args[index].AsStringUnsafe();
			if (TryParseFetchLevel(raw, out var level))
				return level;

			throw args.Error($"argument {index + 1} (fetch_level) is unknown '{raw}'. Supported: \"http-client\", \"browser\", \"stealth-browser\".");
		}

		private static bool TryParseFetchLevel(string value, out WebFetchLevel level)
		{
			var normalized = value.Trim().ToLowerInvariant().Replace('_', '-');
			foreach (var (candidate, name) in KebabEnumNames<WebFetchLevel>.Names)
			{
				if (name == normalized)
				{
					level = candidate;
					return true;
				}
			}

			if (Enum.TryParse(value.Trim(), ignoreCase: true, out level) && Enum.IsDefined(level))
				return true;

			level = default;
			return false;
		}

		private static HttpClient CreateClient(bool addHeaders)
		{
			var handler = new SocketsHttpHandler
			{
				AutomaticDecompression = DecompressionMethods.All
			};

			var client = new HttpClient(handler)
			{
				Timeout = Timeout.InfiniteTimeSpan
			};

			if (addHeaders)
			{
				client.DefaultRequestHeaders.Add("User-Agent",
					"Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/91.0.4472.124 Safari/537.36");
				client.DefaultRequestHeaders.Add("Accept",
					"text/html,application/xhtml+xml,application/xml;q=0.9,image/webp,*/*;q=0.8");
				client.DefaultRequestHeaders.Add("Accept-Language", "en-US,en;q=0.5");
				client.DefaultRequestHeaders.Add("Connection", "keep-alive");
				client.DefaultRequestHeaders.Add("Upgrade-Insecure-Requests", "1");
			}

			return client;
		}
	}
}
