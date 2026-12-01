using System.Text;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Settings;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Support;
using LLMDesktopAssistant.Tools.MVVM.Diff;
using LLMDesktopAssistant.Utils.Files;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.Loading;
using LLMDesktopAssistant.Addons.Management;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Tools.Implementations.Filesystem
{
	/// <summary>
	/// Tool module providing file write operations with integrated diff output.
	/// When overwriting an existing file, it computes and shows a line-based diff
	/// of the changes using a pure C# LCS-based algorithm (no git dependency).
	/// </summary>
	[ToolModule]
	public class FilesystemWriteToolModule : FileSystemEditBaseToolModule
	{
		private readonly IWorkingDirectoryAccessService _fileAccess;
		private readonly IAddonPathImpactDetector _addonDetector;
		private readonly IAddonManagerInvalidator _addonInvalidator;

		public FilesystemWriteToolModule(IWorkingDirectoryAccessService fileAccess,
			IAddonPathImpactDetector addonDetector, IAddonManagerInvalidator addonInvalidator)
		{
			_fileAccess = fileAccess;
			_addonDetector = addonDetector;
			_addonInvalidator = addonInvalidator;

			AddTool(new ToolInitializationInfo
			{
				Executor = WriteFile,
				StreamingAnalyzer = WriteFileStream,
				PreviewExecutor = WriteFilePreview,
				Approval = InitializeWriteFileApproval,
				Recomputer = WriteFileRecompute,
				Name = "fs-write_file",
				Description = "Writes text content to a file inside working directory.",
				NameKey = Locale.GetKey("tool.name.fs-write_file"),
				DescriptionKey = Locale.GetKey("tool.description.fs-write_file"),
				CategoryKey = Locale.GetKey("tool.category.filesystem"),
				DefaultExpectedBehaviour = ToolBehaviour.FileEdit | ToolBehaviour.FileDirectoryCreate | ToolBehaviour.AccessOutsideWorkdir |
					ToolBehaviour.AddonPackEdit | ToolBehaviour.PromptEdit | ToolBehaviour.ScriptEdit,
				InitializedDecisions = ToolPolicyDecision.Approve | ToolPolicyDecision.Ask,
				SyncAnalyzer = FilesystemSynchronizationAnalyzer.AnalyzeFileWrite
			});
		}

		private StreamingToolAnalysisResult WriteFileStream(
			IToolExecutionContext ctx,
			string? path,
			string? content,
			bool append = false)
		{
			path ??= "?";

			int lines = 0;
			if (content != null)
				foreach (var line in content.EnumerateLines())
					lines++;

			ctx.Call.SetStatusTitle(LocalizationManager.LocalizeStaticFormat("tool.status.fs-write_file.streaming_status",
				path != null ? $"**{path.MarkdownEscape()}**" : string.Empty,
				lines));

			return StreamingToolAnalysisResult.Continue;
		}

		private sealed class WriteFileContext : DiffSharedContext
		{
		}

		/// <summary>
		/// Recomputes what the call would write from the current arguments: the old content, the new
		/// content, the diff and the card. Runs before preview and after every argument substitution.
		/// </summary>
		/// <param name="ctx">The invocation whose arguments changed.</param>
		/// <param name="path">The file to write.</param>
		/// <param name="content">The content to write.</param>
		/// <param name="append">Whether the content is appended to the existing file.</param>
		private void WriteFileRecompute(
			IToolExecutionContext ctx,
			string path,
			string content,
			bool append = false)
		{
			try
			{
				var fullPath = _fileAccess.CheckedAccessPath(path, DirectoryAccessMode.ReadWrite, out var isAccessed);
				var fileExisted = File.Exists(fullPath);
				var addonKind = _addonDetector.Detect(path, isFile: true,
					fileExisted ? FileOperation.Edit : FileOperation.Create,
					fileExisted ? null : FileUtils.GetExistingAncestorDirectory(fullPath));

				TextFileContent? source = null;
				string oldContent;
				try
				{
					source = fileExisted ? TextFileContent.Read(fullPath) : null;
					oldContent = source?.Text ?? string.Empty;
				}
				catch
				{
					ctx.SharedContext = new WriteFileContext { Interrupt = false };
					return;
				}

				var newContent = append && fileExisted ? oldContent + content : content;
				if (source != null)
					newContent = TextFileContent.Normalize(newContent);

				var unchanged = fileExisted && oldContent == newContent;

				ctx.Call.ExpectedBehaviour =
					(unchanged ? ToolBehaviour.None :
						fileExisted ? ToolBehaviour.FileEdit : ToolBehaviour.FileDirectoryCreate) |
					(!isAccessed ? ToolBehaviour.AccessOutsideWorkdir : ToolBehaviour.None) |
					AddonKindToolBehaviourConverter.Convert(addonKind);

				if (unchanged)
				{
					var unchangedShared = CreateShared(fullPath, addonKind, source, oldContent, oldContent, EmptyDiff(), null);
					unchangedShared.Interrupt = true;
					ctx.SharedContext = unchangedShared;
					ctx.Call.SetStatus(Material.Icons.MaterialIconKind.FileQuestion,
						LocalizationManager.LocalizeStaticFormat("tool.status.fs-edit.changes_none", $"**{path}**"));
					return;
				}

				var (diffView, fullDiff) = PrepareDiff(ctx, path, oldContent, newContent);
				ctx.SharedContext = CreateShared(fullPath, addonKind, source, oldContent, newContent, fullDiff, diffView);

				ctx.Call.SetStatus(Material.Icons.MaterialIconKind.FilePlus, $"**{path.MarkdownEscape()}**");
			}
			catch (Exception ex)
			{
				ctx.SharedContext = new WriteFileContext { Interrupt = false };
				ctx.Call.SetResult($"Error writing file: {ex.Message}");
			}
		}

		private PreviewToolExecutionResult? WriteFilePreview(
			IToolExecutionContext ctx,
			[SharedContext] WriteFileContext sharedCtx,
			string path,
			string content,
			bool append = false)
		{
			if (sharedCtx.Interrupt is { } interrupt)
				return new PreviewToolExecutionResult { InterruptingSuccess = interrupt };

			return new PreviewToolExecutionResult
			{
				InitializedDecisions = ctx.RunningInUi ? null : ToolPolicyDecision.None
			};
		}

		private static WriteFileContext CreateShared(string path, AddonKind addonKind, TextFileContent? source,
			string originalContent, string previewedContent, HunkGroups fullDiff, TextDiffAdditionalViewModel? diffView) => new()
		{
			Path = path,
			AddonKind = addonKind,
			Source = source,
			OriginalContent = originalContent,
			PreviewedContent = previewedContent,
			FullDiff = fullDiff,
			DiffView = diffView
		};

		private static Task<ToolApprovalContext?> InitializeWriteFileApproval(
			IToolExecutionContext ctx,
			[SharedContext] WriteFileContext? sharedCtx,
			CancellationToken cancellationToken) =>
			InitializeDiffApprovalAsync(ctx, sharedCtx, cancellationToken);

		private async Task<ToolExecutionResult> WriteFile(
			[SharedContext] WriteFileContext? sharedCtx,
			IToolExecutionContext ctx,
			CancellationToken cancellationToken,
			[MainArgument] [PathArgument(File = true, Directory = false)] string path,
			string content,
			bool append = false)
		{
			try
			{
				var fullPath = sharedCtx?.Path ?? _fileAccess.AccessPath(path, DirectoryAccessMode.ReadWrite);
				var fileExisted = File.Exists(fullPath);
				var addonKind = sharedCtx?.AddonKind ?? _addonDetector.Detect(path, isFile: true,
					fileExisted ? FileOperation.Edit : FileOperation.Create,
					fileExisted ? null : FileUtils.GetExistingAncestorDirectory(fullPath));
				var dir = Path.GetDirectoryName(fullPath);

				if (!Directory.Exists(dir))
					Directory.CreateDirectory(dir!);

				var source = sharedCtx?.Source ??
					(fileExisted ? TextFileContent.Read(fullPath) : null);
				var oldContent = sharedCtx?.OriginalContent ?? source?.Text ?? string.Empty;
				var newContent = sharedCtx?.PreviewedContent ??
					(append && fileExisted ? oldContent + content : content);
				if (sharedCtx?.PreviewedContent == null && source != null)
					newContent = TextFileContent.Normalize(newContent);

				if (fileExisted && oldContent == newContent)
				{
					ctx.Call.SetStatus(Material.Icons.MaterialIconKind.FileQuestion,
						LocalizationManager.LocalizeStaticFormat("tool.status.fs-edit.changes_none", $"**{path}**"));
					ctx.Call.SetResult($"File {path} already contains the same content.");
					return ToolExecutionResult.Succeeded;
				}

				var result = sharedCtx is null
					? BuildUnpreviewedResult(oldContent, newContent)
					: BuildDiffResult(sharedCtx);

				if (sharedCtx?.Approved == false ||
					(sharedCtx?.Approved == true && !result.AppliedDiff.HasGroups))
				{
					ctx.Call.SetStatus(Material.Icons.MaterialIconKind.FileDiscard, $"**{path.MarkdownEscape()}**");
					ctx.Call.SetResult("User has rejected the changes, none has applied.");
					return ToolExecutionResult.Succeeded;
				}

				if (source != null)
					await source.WriteAsync(fullPath, result.NewContent, cancellationToken);
				else
					await File.WriteAllTextAsync(fullPath, result.NewContent, cancellationToken);
				_addonInvalidator.Invalidate(addonKind);

				var fileInfo = new FileInfo(fullPath);
				var size = FileUtils.BytesToDisplaySize(fileInfo.Length);

				if (!fileExisted)
				{
					var created = new StringBuilder();
					created.AppendLine($"File: {path}");
					created.AppendLine($"Operation: Write");
					created.AppendLine($"Size: {fileInfo.Length} bytes ~ ({size})");

					ctx.Call.SetStatus(Material.Icons.MaterialIconKind.FilePlus, $"**{path.MarkdownEscape()}**");
					ctx.Call.SetResult(created.ToString());
					return ToolExecutionResult.Succeeded;
				}

				var output = new StringBuilder();
				output.AppendLine($"File: {path}");
				output.AppendLine($"Operation: {(append ? "Append" : "Write")}");
				output.AppendLine($"New size: {fileInfo.Length} bytes ~ ({size})");

				string changesTitlePostfix = string.Empty;
				var diff = result.AppliedDiff;
				if (diff.HasGroups)
				{
					var (removed, added) = diff.GetChangeCounts();
					changesTitlePostfix = $" *(-{removed} +{added})*";

					output.AppendLine($"File edited successfully. *(-{removed} +{added})*");
					output.AppendLine("[CHANGES]:");
					output.AppendLine(diff.ToString());
				}
				if (result.RejectedDiff.HasGroups)
				{
					output.AppendLine("[REJECTED CHANGES BY THE USER, THESE ARE NOT APPLIED]:");
					output.AppendLine(result.RejectedDiff.ToString());
				}
				if (!result.Diff.HasGroups)
				{
					output.AppendLine("No changes has been applied.");
				}

				var warning = source?.GetDecodingWarning();
				if (warning != null)
					output.AppendLine(warning);

				ctx.Call.SetStatus(
					warning != null
						? Material.Icons.MaterialIconKind.FileAlert
						: append ? Material.Icons.MaterialIconKind.FileEdit : Material.Icons.MaterialIconKind.FileCheck,
					$"**{path}**{changesTitlePostfix}");
				ctx.Call.SetResult(output.ToString());
				return ToolExecutionResult.Succeeded;
			}
			catch (Exception ex)
			{
				ctx.Call.SetStatus(Material.Icons.MaterialIconKind.FileAlert, $"**{path.MarkdownEscape()}**");
				ctx.Call.SetResult($"Error writing file: {ex.Message}");
				return ToolExecutionResult.Failed;
			}
		}
	}
}
