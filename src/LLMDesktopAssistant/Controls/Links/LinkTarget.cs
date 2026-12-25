using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Controls.Links;

/// <summary>
/// Classifies link text without touching the filesystem or resolving relative paths.
/// </summary>
internal sealed record LinkTarget(LinkKind Kind, string Address, LocaleKeyBase? Reason = null)
{
	/// <summary>
	/// Gets whether the local target is a UNC/network path that hover must not probe.
	/// </summary>
	public bool IsNetworkPath => Kind == LinkKind.Local &&
		(Address.StartsWith(@"\\", StringComparison.Ordinal) || Address.StartsWith("//", StringComparison.Ordinal));

	/// <summary>
	/// Encodes a native path, including literal percent characters, as a file URI for Markdown.
	/// </summary>
	public static string ToFileUri(string absolutePath)
	{
		var path = OperatingSystem.IsWindows() ? absolutePath.Replace('\\', '/') : absolutePath;
		var escaped = Uri.EscapeDataString(path).Replace("%2F", "/", StringComparison.Ordinal);
		if (OperatingSystem.IsWindows())
		{
			if (path.StartsWith("//", StringComparison.Ordinal))
			{
				return "file:" + escaped;
			}

			// Only the drive separator is URI syntax. Percent signs in native filenames are data.
			return "file:///" + path[..2] + escaped[4..];
		}

		return "file://" + escaped;
	}

	/// <summary>
	/// Parses an address into a typed target; relative paths resolve against the document base path when it is known.
	/// </summary>
	public static LinkTarget Parse(string value, string? basePath = null)
	{
		if (string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl))
		{
			return new LinkTarget(LinkKind.Unsupported, value, Locale.GetKey("message.link.unsupported.empty"));
		}

		// Check native paths before URI parsing: a literal '%' in a filename is not URI encoding.
		var isWindowsPath = value.Length >= 3 && char.IsAsciiLetter(value[0]) && value[1] == ':' && value[2] is '\\' or '/';
		var isUncPath = value.StartsWith(@"\\", StringComparison.Ordinal) || value.StartsWith("//", StringComparison.Ordinal);
		if (isWindowsPath || isUncPath)
		{
			return OperatingSystem.IsWindows()
				? Local(value)
				: new LinkTarget(LinkKind.Unsupported, value, Locale.GetKey("message.link.unsupported.windows_path"));
		}

		if (value.StartsWith('/'))
		{
			return OperatingSystem.IsWindows()
				? new LinkTarget(LinkKind.Unsupported, value, Locale.GetKey("message.link.unsupported.unix_path"))
				: Local(value);
		}

		if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
		{
			if (!string.IsNullOrWhiteSpace(basePath))
			{
				var pathPart = value.Split(['#', '?'], 2)[0];
				if (!string.IsNullOrWhiteSpace(pathPart))
				{
					try
					{
						return Local(Path.GetFullPath(Path.Combine(basePath, pathPart)));
					}
					catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
					{
						return new LinkTarget(LinkKind.Unsupported, value, Locale.GetKey("message.link.unsupported.invalid_path"));
					}
				}
			}

			return new LinkTarget(LinkKind.Unsupported, value, Locale.GetKey("message.link.unsupported.relative"));
		}

		if (uri.Scheme is "http" or "https")
		{
			return new LinkTarget(LinkKind.Web, uri.AbsoluteUri);
		}

		if (uri.IsFile)
		{
			if (!OperatingSystem.IsWindows() && !string.IsNullOrEmpty(uri.Host) && uri.Host != "localhost")
			{
				return new LinkTarget(LinkKind.Unsupported, value, Locale.GetKey("message.link.unsupported.foreign_file_host"));
			}

			var path = uri.LocalPath;
			if (!Path.IsPathFullyQualified(path))
			{
				return new LinkTarget(LinkKind.Unsupported, value, Locale.GetKey("message.link.unsupported.relative_file_uri"));
			}

			// Uri may map file:///C:/... to /C:/... on Unix. Do not mistake it for a native path.
			if (!OperatingSystem.IsWindows() && path.Length >= 4 && path[0] == '/' && char.IsAsciiLetter(path[1]) && path[2] == ':')
			{
				return new LinkTarget(LinkKind.Unsupported, value, Locale.GetKey("message.link.unsupported.drive_in_file_uri"));
			}

			return Local(path);
		}

		return new LinkTarget(LinkKind.Unsupported, value,
			Locale.GetFormattedKey("message.link.unsupported.scheme", uri.Scheme));
	}

	private static LinkTarget Local(string path)
	{
		try
		{
			if (path.Any(char.IsControl))
			{
				return new LinkTarget(LinkKind.Unsupported, path, Locale.GetKey("message.link.unsupported.control_characters"));
			}

			var absolutePath = Path.GetFullPath(path);
			if (OperatingSystem.IsWindows() &&
				(absolutePath.StartsWith(@"\\?\", StringComparison.Ordinal) || absolutePath.StartsWith(@"\\.\", StringComparison.Ordinal)))
			{
				return new LinkTarget(LinkKind.Unsupported, path, Locale.GetKey("message.link.unsupported.device_path"));
			}

			return new LinkTarget(LinkKind.Local, absolutePath);
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
		{
			return new LinkTarget(LinkKind.Unsupported, path, Locale.GetKey("message.link.unsupported.invalid_path"));
		}
	}
}

internal enum LinkKind
{
	Web,
	Local,
	Unsupported
}

internal enum LinkAction
{
	Reveal,
	Open,
	OpenWith,
	SaveAs,
	CopyAddress,
	CopyText,
	RevealParent
}

internal enum LinkOperationStatus
{
	Accepted,
	Canceled,
	Unavailable,
	Failed
}

/// <summary>
/// Accepted means that the platform accepted the request, not that another application finished opening it.
/// </summary>
internal sealed record LinkOperationResult(LinkOperationStatus Status, LocaleKeyBase Message);
