using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using LLMDesktopAssistant.Controls.Dialogs;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Services.Instances;
using Serilog;

namespace LLMDesktopAssistant.Controls.Links;

/// <summary>
/// The single policy boundary for opening links from Markdown and its context menu.
/// </summary>
internal sealed class LinkActions(Control owner)
{
	private static readonly HashSet<string> ExecutionExtensions = new(StringComparer.OrdinalIgnoreCase)
	{
		".exe", ".com", ".bat", ".cmd", ".ps1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta",
		".scr", ".cpl", ".msi", ".msp", ".reg", ".lnk", ".url", ".desktop", ".app", ".command",
		".sh", ".bash", ".zsh", ".fish", ".py", ".pyw", ".pl", ".rb", ".jar", ".scpt"
	};

	public static bool HasExecutionExtension(string path) => ExecutionExtensions.Contains(Path.GetExtension(path.TrimEnd(' ', '.')));

	public async Task<LinkOperationResult> ExecuteAsync(
		LinkTarget target,
		LinkAction action,
		string label,
		CancellationToken cancellationToken)
	{
		try
		{
			cancellationToken.ThrowIfCancellationRequested();
			var topLevel = TopLevel.GetTopLevel(owner);
			if (topLevel is null)
			{
				return new LinkOperationResult(LinkOperationStatus.Unavailable, Locale.GetKey("message.link.result.no_window"));
			}

			if (action is LinkAction.CopyAddress or LinkAction.CopyText)
			{
				if (topLevel.Clipboard is not { } clipboard)
				{
					return new LinkOperationResult(LinkOperationStatus.Unavailable, Locale.GetKey("message.link.result.no_clipboard"));
				}

				await clipboard.SetTextAsync(action == LinkAction.CopyText ? label : target.Address);
				return new LinkOperationResult(LinkOperationStatus.Accepted, Locale.GetKey("message.link.result.copied"));
			}

			if (target.Kind == LinkKind.Unsupported)
			{
				return new LinkOperationResult(LinkOperationStatus.Unavailable,
					target.Reason ?? Locale.GetKey("message.link.result.unsupported"));
			}

			if (target.Kind == LinkKind.Web)
			{
				if (action != LinkAction.Open)
				{
					return new LinkOperationResult(LinkOperationStatus.Unavailable, Locale.GetKey("message.link.result.local_only"));
				}

				var accepted = await topLevel.Launcher.LaunchUriAsync(new Uri(target.Address));
				return Accepted(accepted, Locale.GetKey("message.link.result.browser_accepted"));
			}

			var explorer = ServiceRegistry.Provider?.GetService<IExplorerOpener>();
			if (action == LinkAction.RevealParent)
			{
				var parent = await Task.Run(() => FindExistingParent(target.Address), cancellationToken);
				if (parent is null)
				{
					return new LinkOperationResult(LinkOperationStatus.Failed, Locale.GetKey("message.link.result.no_parent"));
				}

				var opened = explorer?.OpenDirectory(parent) ?? false;
				return Accepted(opened, Locale.GetKey("message.link.result.reveal_accepted"));
			}

			var attributes = await Task.Run(() => File.GetAttributes(target.Address), cancellationToken);
			var isDirectory = attributes.HasFlag(FileAttributes.Directory);
			if (action == LinkAction.Reveal)
			{
				if (explorer is null)
				{
					return new LinkOperationResult(LinkOperationStatus.Unavailable, Locale.GetKey("message.link.result.no_file_ops"));
				}

				var revealed = isDirectory
					? explorer.OpenDirectory(target.Address)
					: explorer.ShowFileInExplorer(target.Address);
				return Accepted(revealed, Locale.GetKey("message.link.result.reveal_accepted"));
			}

			if (action == LinkAction.SaveAs)
			{
				return isDirectory
					? new LinkOperationResult(LinkOperationStatus.Unavailable, Locale.GetKey("message.link.result.save_no_dir"))
					: await SaveAsAsync(topLevel, target.Address, cancellationToken);
			}

			if (action == LinkAction.OpenWith && isDirectory)
			{
				return new LinkOperationResult(LinkOperationStatus.Unavailable, Locale.GetKey("message.link.result.open_with_file_only"));
			}

			var canExecute = await Task.Run(() => IsExecutionCandidate(target.Address, isDirectory), cancellationToken);
			if (action == LinkAction.OpenWith)
			{
				if (!OperatingSystem.IsWindows())
				{
					return new LinkOperationResult(LinkOperationStatus.Unavailable, Locale.GetKey("message.link.result.open_with_unavailable"));
				}

				if (canExecute && !await ConfirmExecutableAsync(topLevel, target.Address, isOpenWith: true) is true)
				{
					return Canceled();
				}

				return OpenWithWindows(target.Address, topLevel);
			}

			if (canExecute)
			{
				var choice = await DialogManager.ShowDialogAsync(new ConfirmDialogViewModel
				{
					Title = Locale.GetKey("message.link.confirm.run.title").Value,
					Description = Locale.GetFormattedKey("message.link.confirm.run.description", target.Address).Value,
					ConfirmText = Locale.GetKey("message.link.confirm.run.button").Value,
					CancelText = Locale.GetKey("common.cancel").Value,
					IsDanger = true
				});
				if (choice is not true)
				{
					return Canceled();
				}
			}

			var hasAccepted = isDirectory
				? await topLevel.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(target.Address))
				: await topLevel.Launcher.LaunchFileInfoAsync(new FileInfo(target.Address));
			return Accepted(hasAccepted, canExecute
				? Locale.GetKey("message.link.result.run_accepted")
				: Locale.GetKey("message.link.result.open_accepted"));
		}
		catch (OperationCanceledException)
		{
			return Canceled();
		}
		catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
		{
			return new LinkOperationResult(LinkOperationStatus.Failed, Locale.GetKey("message.link.result.missing"));
		}
		catch (Exception exception)
		{
			Log.Error(exception, "Link action failed: {Action} {Address}", action, target.Address);
			return new LinkOperationResult(LinkOperationStatus.Failed, Locale.GetConstKey(exception.Message));
		}
	}

	private async Task<bool?> ConfirmExecutableAsync(TopLevel topLevel, string path, bool isOpenWith)
	{
		var result = await DialogManager.ShowDialogAsync(new ConfirmDialogViewModel
		{
			Title = Locale.GetKey(isOpenWith ? "message.link.confirm.run.open_with_title" : "message.link.confirm.run.title").Value,
			Description = Locale.GetFormattedKey("message.link.confirm.run.description", path).Value,
			ConfirmText = Locale.GetKey(isOpenWith ? "message.link.confirm.run.open_with_button" : "message.link.confirm.run.button").Value,
			CancelText = Locale.GetKey("common.cancel").Value,
			IsDanger = true
		});
		return result is true;
	}

	private static LinkOperationResult Canceled()
		=> new(LinkOperationStatus.Canceled, Locale.GetKey("message.link.result.canceled"));

	private static LinkOperationResult Accepted(bool hasAccepted, LocaleKeyBase message)
		=> new(hasAccepted ? LinkOperationStatus.Accepted : LinkOperationStatus.Failed,
			hasAccepted ? message : Locale.GetKey("message.link.result.rejected"));

	private static string? FindExistingParent(string path)
	{
		var parent = Path.GetDirectoryName(path);
		while (parent is not null)
		{
			if (Directory.Exists(parent))
			{
				return parent;
			}

			parent = Path.GetDirectoryName(parent);
		}

		return null;
	}

	private static bool IsExecutionCandidate(string path, bool isDirectory)
	{
		if (!File.Exists(path) && !Directory.Exists(path))
		{
			return false;
		}

		if (isDirectory)
		{
			return OperatingSystem.IsMacOS() && Path.GetExtension(path).Equals(".app", StringComparison.OrdinalIgnoreCase);
		}

		if (HasExecutionExtension(path))
		{
			return true;
		}

		if (!OperatingSystem.IsWindows())
		{
			var mode = File.GetUnixFileMode(path);
			if ((mode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0)
			{
				return true;
			}
		}

		using var stream = File.OpenRead(path);
		Span<byte> header = stackalloc byte[4];
		var count = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
		return count >= 2 && (header[..2].SequenceEqual("MZ"u8) || header[..2].SequenceEqual("#!"u8)) ||
			count == 4 && (header.SequenceEqual<byte>([0x7f, 0x45, 0x4c, 0x46]) ||
				header.SequenceEqual<byte>([0xcf, 0xfa, 0xed, 0xfe]) || header.SequenceEqual<byte>([0xfe, 0xed, 0xfa, 0xcf]) ||
				header.SequenceEqual<byte>([0xca, 0xfe, 0xba, 0xbe]));
	}

	private static async Task<LinkOperationResult> SaveAsAsync(TopLevel topLevel, string source, CancellationToken cancellationToken)
	{
		if (!topLevel.StorageProvider.CanSave)
		{
			return new LinkOperationResult(LinkOperationStatus.Unavailable, Locale.GetKey("message.link.result.save_no_dialog"));
		}

		using var destination = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
		{
			Title = Locale.Get("message.link.menu.save_as"),
			SuggestedFileName = Path.GetFileName(source),
			ShowOverwritePrompt = true
		});
		if (destination is null)
		{
			return new LinkOperationResult(LinkOperationStatus.Canceled, Locale.GetKey("message.link.result.save_canceled"));
		}

		if (destination.TryGetLocalPath() is { } localPath)
		{
			await Task.Run(() => File.Copy(source, localPath, overwrite: true), cancellationToken);
		}
		else
		{
			await using var input = File.OpenRead(source);
			await using var output = await destination.OpenWriteAsync();
			await input.CopyToAsync(output, cancellationToken);
			if (output.CanSeek)
			{
				output.SetLength(output.Position);
			}
		}

		return new LinkOperationResult(LinkOperationStatus.Accepted, Locale.GetKey("message.link.result.save_accepted"));
	}

	private static LinkOperationResult OpenWithWindows(string path, TopLevel topLevel)
	{
		var ownerHandle = topLevel.TryGetPlatformHandle()?.Handle ?? nint.Zero;
		var info = new OpenAsInfo { File = path, Flags = 0x00000004 | 0x00000020 };
		var result = SHOpenWithDialog(ownerHandle, ref info);
		if (result is unchecked((int)0x800704c7) or unchecked((int)0x80004004))
		{
			return new LinkOperationResult(LinkOperationStatus.Canceled, Locale.GetKey("message.link.result.open_with_canceled"));
		}

		if (result < 0)
		{
			Marshal.ThrowExceptionForHR(result);
		}

		return new LinkOperationResult(LinkOperationStatus.Accepted, Locale.GetKey("message.link.result.open_with_accepted"));
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct OpenAsInfo
	{
		[MarshalAs(UnmanagedType.LPWStr)] public string File;
		[MarshalAs(UnmanagedType.LPWStr)] public string? Class;
		public uint Flags;
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern int SHOpenWithDialog(nint owner, ref OpenAsInfo info);
}
