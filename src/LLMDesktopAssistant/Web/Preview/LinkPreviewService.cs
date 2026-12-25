using System.Net;
using System.Net.Http.Headers;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Services;

namespace LLMDesktopAssistant.Web.Preview;

/// <summary>
/// A loaded web page preview: text metadata plus raw, validated image bytes.
/// </summary>
public record WebPreview(string? Title, string? Description, byte[]? Cover, byte[]? Icon, LocaleKeyBase? Note);

/// <summary>
/// Owns the dedicated link-preview HTTP client, a small session cache and coalesced requests.
/// Clearing a hover cancels its wait, not another waiter for the same URL.
/// </summary>
[Service]
public sealed class LinkPreviewService : Disposable
{
	private const int MaxCoverBytes = 2 * 1024 * 1024;
	private const int MaxIconBytes = 128 * 1024;
	private const int MaxConcurrentPreviews = 2;
	private const int CacheCapacity = 12;
	private const int MaxRedirects = 3;
	private static readonly TimeSpan RequestBudget = TimeSpan.FromSeconds(10);
	private static readonly TimeSpan MediaBudget = TimeSpan.FromSeconds(2);
	private static readonly TimeSpan RootIconBudget = TimeSpan.FromSeconds(4);

	private readonly HttpClient _linkPreviewClient;
	private readonly TimeSpan _requestBudget;
	private readonly CancellationTokenSource _lifetime = new();
	private readonly object _gate = new();
	private readonly Dictionary<string, PreviewCacheEntry> _cache = new(StringComparer.Ordinal);
	private readonly Dictionary<string, PendingPreview> _pending = new(StringComparer.Ordinal);
	private bool _isDisposed;

	/// <summary>
	/// Creates the shared preview service.
	/// </summary>
	public LinkPreviewService() : this(PreviewTransport.CreateClient(), RequestBudget)
	{
	}

	public LinkPreviewService(HttpClient linkPreviewClient, TimeSpan requestBudget)
	{
		_linkPreviewClient = linkPreviewClient;
		_requestBudget = requestBudget;
	}

	public WebPreview? GetCached(Uri address)
	{
		lock (_gate)
		{
			return _cache.TryGetValue(address.GetLeftPart(UriPartial.Query), out var entry) && entry.ExpiresAt > DateTimeOffset.UtcNow
				? entry.Preview
				: null;
		}
	}

	public Task<WebPreview> GetAsync(Uri address, CancellationToken cancellationToken, IProgress<WebPreview>? progress = null)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (!PreviewTransport.IsAllowed(address))
		{
			return Task.FromResult(Unavailable(Locale.GetKey("message.link.preview.restricted")));
		}

		// Fragments never reach the server. Paths and queries remain case-sensitive.
		var uri = new Uri(address.GetLeftPart(UriPartial.Query));
		var key = uri.AbsoluteUri;
		lock (_gate)
		{
			ObjectDisposedException.ThrowIf(_isDisposed, this);
			if (_cache.TryGetValue(key, out var entry) && entry.ExpiresAt > DateTimeOffset.UtcNow)
			{
				return Task.FromResult(entry.Preview);
			}

			if (_pending.TryGetValue(key, out var pending))
			{
				return WaitAsync(pending, progress, cancellationToken);
			}

			if (_pending.Count >= MaxConcurrentPreviews)
			{
				return Task.FromResult(Unavailable(Locale.GetKey("message.link.preview.busy")));
			}

			var lifetimeToken = _lifetime.Token;
			var stages = new TaskCompletionSource<PreviewStages?>(TaskCreationOptions.RunContinuationsAsynchronously);
			pending = new PendingPreview(stages.Task, Task.Run(() => FetchAndCacheAsync(uri, key, stages, lifetimeToken)));
			_pending.Add(key, pending);
			return WaitAsync(pending, progress, cancellationToken);
		}
	}

	protected override void Dispose(bool disposing)
	{
		base.Dispose(disposing);

		if (disposing)
		{
			lock (_gate)
			{
				if (_isDisposed)
				{
					return;
				}

				_isDisposed = true;
				_cache.Clear();
				_lifetime.Cancel();
				_linkPreviewClient.Dispose();
				_lifetime.Dispose();
			}
		}
	}

	private static async Task<WebPreview> WaitAsync(PendingPreview pending, IProgress<WebPreview>? progress, CancellationToken cancellationToken)
	{
		if (progress is not null && await pending.Stages.WaitAsync(cancellationToken).ConfigureAwait(false) is { } stages)
		{
			progress.Report(stages.Text);

			// Publish whichever asset finishes first. The final result carries both assets.
			var first = await Task.WhenAny(stages.Icon, stages.Cover).WaitAsync(cancellationToken).ConfigureAwait(false);
			if (first.IsCompletedSuccessfully && first.Result is { } bytes)
			{
				progress.Report(first == stages.Icon
					? stages.Text with { Icon = bytes }
					: stages.Text with { Cover = bytes });
			}
		}

		return await pending.Complete.WaitAsync(cancellationToken).ConfigureAwait(false);
	}

	private async Task<WebPreview> FetchAndCacheAsync(
		Uri uri,
		string key,
		TaskCompletionSource<PreviewStages?> stages,
		CancellationToken lifetimeToken)
	{
		WebPreview result;
		using var budget = CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken);
		budget.CancelAfter(_requestBudget);
		try
		{
			var (pageAddress, metadata) = await FetchAsync(uri, isHtml: true, WebPreviewMetadata.ReadAsync, budget.Token)
				.ConfigureAwait(false);
			var text = new WebPreview(metadata.Title, metadata.Description, null, null, null);
			var iconTask = FetchIconAsync(pageAddress, metadata.Icon, budget.Token);
			var coverTask = FetchImageAsync(metadata.Cover, isIcon: false, MediaBudget, budget.Token);
			stages.TrySetResult(new PreviewStages(text, iconTask, coverTask));
			await Task.WhenAll(iconTask, coverTask).ConfigureAwait(false);
			var icon = await iconTask.ConfigureAwait(false);
			var cover = await coverTask.ConfigureAwait(false);
			result = text with { Cover = cover, Icon = icon };
		}
		catch (OperationCanceledException)
		{
			result = Unavailable(Locale.GetKey("message.link.preview.timeout"));
		}
		catch (PreviewRejectedException exception)
		{
			result = Unavailable(exception.Key);
		}
		catch (Exception exception) when (exception is HttpRequestException or IOException or ObjectDisposedException)
		{
			result = Unavailable(Locale.GetKey("message.link.preview.fetch_failed"));
		}
		catch (Exception)
		{
			result = Unavailable(Locale.GetKey("message.link.preview.read_failed"));
		}
		finally
		{
			stages.TrySetResult(null);
		}

		lock (_gate)
		{
			_pending.Remove(key);
			if (!_isDisposed)
			{
				if (!_cache.ContainsKey(key) && _cache.Count >= CacheCapacity)
				{
					_cache.Remove(_cache.MinBy(pair => pair.Value.ExpiresAt).Key);
				}

				var ttl = result.Note is null ? TimeSpan.FromMinutes(10) : TimeSpan.FromSeconds(30);
				_cache[key] = new PreviewCacheEntry(result, DateTimeOffset.UtcNow + ttl);
			}
		}

		return result;
	}

	private async Task<byte[]?> FetchIconAsync(Uri pageAddress, Uri? declaredIcon, CancellationToken cancellationToken)
	{
		var fallback = new Uri(pageAddress, "/favicon.ico");
		if (declaredIcon is not null && declaredIcon != fallback)
		{
			var icon = await FetchImageAsync(declaredIcon, isIcon: true, MediaBudget, cancellationToken).ConfigureAwait(false);
			if (icon is not null)
			{
				return icon;
			}
		}

		// Stopping the HTML response at the head can close that connection. Give the
		// origin icon time for a fresh proxy tunnel / TLS handshake.
		return await FetchImageAsync(fallback, isIcon: true, RootIconBudget, cancellationToken).ConfigureAwait(false);
	}

	private async Task<byte[]?> FetchImageAsync(Uri? address, bool isIcon, TimeSpan timeout, CancellationToken cancellationToken)
	{
		if (address is null)
		{
			return null;
		}

		try
		{
			using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			budget.CancelAfter(timeout);
			var byteLimit = isIcon ? MaxIconBytes : MaxCoverBytes;
			var image = await FetchAsync(address, isHtml: false,
				(_, content, token) => ReadImageAsync(content, byteLimit, token), budget.Token).ConfigureAwait(false);
			return ValidateRaster(image.Body);
		}
		catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException)
		{
			// A missing or rejected image must not discard the page metadata.
			return null;
		}
	}

	private async Task<(Uri Address, T Body)> FetchAsync<T>(
		Uri uri,
		bool isHtml,
		Func<Uri, HttpContent, CancellationToken, Task<T>> readBody,
		CancellationToken cancellationToken)
	{
		for (var hop = 0; ; hop++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (!PreviewTransport.IsAllowed(uri))
			{
				throw new PreviewRejectedException(Locale.GetKey("message.link.preview.restricted_request"));
			}

			using var request = new HttpRequestMessage(HttpMethod.Get, uri);
			request.Version = HttpVersion.Version11;
			request.VersionPolicy = HttpVersionPolicy.RequestVersionExact;
			request.Headers.UserAgent.Add(new ProductInfoHeaderValue("LLMDesktopAssistant-LinkPreview", "1.0"));
			request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(isHtml ? "text/html" : "image/*"));
			using var response = await _linkPreviewClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
				.ConfigureAwait(false);
			if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or
				HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
			{
				if (hop >= MaxRedirects || response.Headers.Location is not { } location || !Uri.TryCreate(uri, location, out var next))
				{
					throw new PreviewRejectedException(Locale.GetKey("message.link.preview.too_many_redirects"));
				}

				if (uri.Scheme == "https" && next.Scheme != "https")
				{
					throw new PreviewRejectedException(Locale.GetKey("message.link.preview.insecure_redirect"));
				}

				uri = new Uri(next.GetLeftPart(UriPartial.Query));
				continue;
			}

			if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
			{
				throw new PreviewRejectedException(Locale.GetKey("message.link.preview.no_anonymous"));
			}

			response.EnsureSuccessStatusCode();
			var mediaType = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
			if (isHtml ? mediaType is not ("text/html" or "application/xhtml+xml") :
				mediaType is not ("image/png" or "image/jpeg" or "image/webp" or "image/gif" or "image/x-icon" or "image/vnd.microsoft.icon" or "application/octet-stream"))
			{
				throw new PreviewRejectedException(Locale.GetKey("message.link.preview.unsupported_format"));
			}

			return (uri, await readBody(uri, response.Content, cancellationToken).ConfigureAwait(false));
		}
	}

	private static async Task<byte[]> ReadImageAsync(HttpContent content, int byteLimit, CancellationToken cancellationToken)
	{
		if (content.Headers.ContentLength > byteLimit)
		{
			throw new PreviewRejectedException(Locale.GetKey("message.link.preview.too_large"));
		}

		await using var input = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
		using var output = new MemoryStream();
		var buffer = new byte[8192];
		while (true)
		{
			var count = await input.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, byteLimit - (int)output.Length + 1)), cancellationToken)
				.ConfigureAwait(false);
			if (count == 0)
			{
				return output.ToArray();
			}

			if (output.Length + count > byteLimit)
			{
				throw new PreviewRejectedException(Locale.GetKey("message.link.preview.too_large"));
			}

			output.Write(buffer, 0, count);
		}
	}

	/// <summary>
	/// Accepts only the raster formats Avalonia can decode without a file extension, checking the magic bytes.
	/// </summary>
	private static byte[]? ValidateRaster(byte[] bytes)
	{
		ReadOnlySpan<byte> span = bytes;
		var valid = bytes.Length >= 8 && span[..8].SequenceEqual<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ||
			bytes.Length >= 3 && span[..3].SequenceEqual<byte>([0xFF, 0xD8, 0xFF]) ||
			bytes.Length >= 6 && (span[..6].SequenceEqual("GIF87a"u8) || span[..6].SequenceEqual("GIF89a"u8)) ||
			bytes.Length >= 12 && span[..4].SequenceEqual("RIFF"u8) && span[8..12].SequenceEqual("WEBP"u8) ||
			bytes.Length >= 4 && span[..4].SequenceEqual<byte>([0x00, 0x00, 0x01, 0x00]);
		return valid ? bytes : null;
	}

	private static WebPreview Unavailable(LocaleKeyBase note) => new(null, null, null, null, note);

	private sealed record PreviewCacheEntry(WebPreview Preview, DateTimeOffset ExpiresAt);
	private sealed record PreviewStages(WebPreview Text, Task<byte[]?> Icon, Task<byte[]?> Cover);
	private sealed record PendingPreview(Task<PreviewStages?> Stages, Task<WebPreview> Complete);
	private sealed class PreviewRejectedException(LocaleKeyBase message) : IOException(message.Value)
	{
		public LocaleKeyBase Key { get; } = message;
	}
}
