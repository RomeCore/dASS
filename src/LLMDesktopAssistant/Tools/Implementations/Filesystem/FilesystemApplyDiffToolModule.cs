using System.ComponentModel;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Settings;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Support;
using LLMDesktopAssistant.Utils.Files;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.Loading;
using LLMDesktopAssistant.Addons.Management;
using Material.Icons;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Tools.Implementations.Filesystem
{
	[ToolModule]
	public class FilesystemApplyDiffToolModule : FileSystemEditBaseToolModule
	{
		private readonly IWorkingDirectoryAccessService _fileAccess;
		private readonly IAddonPathImpactDetector _addonDetector;
		private readonly IAddonManagerInvalidator _addonInvalidator;

		public FilesystemApplyDiffToolModule(IWorkingDirectoryAccessService fileAccess,
			IAddonPathImpactDetector addonDetector, IAddonManagerInvalidator addonInvalidator)
		{
			_fileAccess = fileAccess;
			_addonDetector = addonDetector;
			_addonInvalidator = addonInvalidator;

			AddTool(new ToolInitializationInfo
			{
				Executor = ApplyDiff,
				StreamingAnalyzer = ApplyDiffStreaming,
				PreviewExecutor = ApplyDiffPreview,
				Approval = InitializeApplyDiffApproval,
				Recomputer = ApplyDiffRecompute,
				Name = "fs-apply_diff",
				Description = """
					Applies diff operations to a file.
					Supports deleting a range of lines and/or inserting text at a specific line.
					Inserting text at a specific line works next way:
					1: first line
					2: second line
					3: third line
					After inserting at 2 line:
					1: first line
					2: inserted line <- insterted here
					3: second line
					4: third line
					Note: Works best if you know line numbers when looking file with fs-explore(showLineNumbers = true)
					""",
				NameKey = Locale.GetKey("tool.name.fs-apply_diff"),
				DescriptionKey = Locale.GetKey("tool.description.fs-apply_diff"),
				CategoryKey = Locale.GetKey("tool.category.filesystem"),
				DefaultExpectedBehaviour = ToolBehaviour.FileEdit | ToolBehaviour.AccessOutsideWorkdir |
					ToolBehaviour.AddonPackEdit | ToolBehaviour.PromptEdit | ToolBehaviour.ScriptEdit,
				InitializedDecisions = ToolPolicyDecision.Approve | ToolPolicyDecision.Ask,
				SyncAnalyzer = FilesystemSynchronizationAnalyzer.AnalyzeFileWrite
			});
		}

		private sealed class FSApplyDiffSharedContext : DiffSharedContext
		{
		}

		private StreamingToolAnalysisResult ApplyDiffStreaming(
			IToolExecutionContext ctx,
			string? path)
		{
			path ??= "?";
			ctx.Call.SetStatus(MaterialIconKind.FileDocumentEdit, $"**{path.MarkdownEscape()}**");
			return StreamingToolAnalysisResult.Continue;
		}

		/// <summary>
		/// Recomputes the change from the current arguments: the file as preview reads it, the edited content,
		/// the diff and the card. Runs before preview and after every argument substitution.
		/// </summary>
		/// <param name="ctx">The invocation whose arguments changed.</param>
		/// <param name="path">The file to edit.</param>
		/// <param name="deleteLines">The range of lines to delete.</param>
		/// <param name="insertBeforeLine">The line to insert before.</param>
		/// <param name="insertText">The text to insert.</param>
		private void ApplyDiffRecompute(
			IToolExecutionContext ctx,
			string path, string? deleteLines, string? insertBeforeLine, string? insertText)
		{
			var fullPath = _fileAccess.CheckedAccessPath(path, DirectoryAccessMode.ReadWrite, out var isAccessed);
			var addonKind = _addonDetector.Detect(path, isFile: true, FileOperation.Edit);

			var accessBehaviour = (!isAccessed ? ToolBehaviour.AccessOutsideWorkdir : ToolBehaviour.None) |
				AddonKindToolBehaviourConverter.Convert(addonKind);
			ctx.Call.ExpectedBehaviour = accessBehaviour;

			if (!File.Exists(fullPath))
			{
				ctx.SharedContext = new FSApplyDiffSharedContext { Interrupt = false };
				ctx.Call.SetStatus(MaterialIconKind.FileDocumentEdit, $"**{path.MarkdownEscape()}**");
				ctx.Call.SetResult($"File or directory not found: {path}");
				return;
			}

			var source = TextFileContent.Read(fullPath);
			var originalContent = source.Text;
			var (newContent, errorMessage) = Edit(originalContent, deleteLines, insertBeforeLine, insertText);

			if (newContent == null || newContent == originalContent)
			{
				ctx.SharedContext = new FSApplyDiffSharedContext
				{
					Path = fullPath,
					AddonKind = addonKind,
					Source = source,
					OriginalContent = originalContent,
					PreviewedContent = originalContent,
					FullDiff = EmptyDiff(),
					Interrupt = true
				};

				ctx.Call.SetStatus(MaterialIconKind.FileQuestion,
					LocalizationManager.LocalizeStaticFormat("tool.status.fs-edit.changes_none", $"**{path}**"));
				ctx.Call.SetResult(errorMessage ??
					"No changes were made to the file. The specified match was not found.");
				return;
			}

			var (diffView, fullDiff) = PrepareDiff(ctx, path, originalContent, newContent);
			ctx.SharedContext = new FSApplyDiffSharedContext
			{
				Path = fullPath!,
				AddonKind = addonKind,
				Source = source,
				OriginalContent = originalContent,
				PreviewedContent = newContent,
				FullDiff = fullDiff,
				DiffView = diffView
			};

			ctx.Call.ExpectedBehaviour = ToolBehaviour.FileEdit | accessBehaviour;
			ctx.Call.SetStatus(MaterialIconKind.FileDocumentEdit, $"**{path.MarkdownEscape()}**");
		}

		private PreviewToolExecutionResult ApplyDiffPreview(
			IToolExecutionContext ctx,
			[SharedContext] FSApplyDiffSharedContext sharedCtx)
		{
			if (sharedCtx.Interrupt is { } interrupt)
				return new PreviewToolExecutionResult { InterruptingSuccess = interrupt };

			return new PreviewToolExecutionResult
			{
				InitializedDecisions = ctx.RunningInUi ? null : ToolPolicyDecision.None
			};
		}

		private static Task<ToolApprovalContext?> InitializeApplyDiffApproval(
			IToolExecutionContext ctx,
			[SharedContext] FSApplyDiffSharedContext? sharedCtx,
			CancellationToken cancellationToken) =>
			InitializeDiffApprovalAsync(ctx, sharedCtx, cancellationToken);

		private async Task<ToolExecutionResult> ApplyDiff(
			[SharedContext] FSApplyDiffSharedContext? sharedCtx,
			IToolExecutionContext ctx,
			CancellationToken cancellationToken,
			[MainArgument] [PathArgument(File = true, Directory = false)] string path,
			[Description("Range of lines to delete, e.g. '10-20' or '10'. If not specified, no lines will be deleted.")]
			string? deleteLines = null,
			[Description("The line number at which to insert text (specified in 'insertText' or 'deleteLines').")]
			string? insertBeforeLine = null,
			[Description("The text to insert at the specified line. Requires the 'insertBeforeLine' to be specified.")]
			string? insertText = null)
		{
			try
			{
				var fullPath = sharedCtx?.Path ?? _fileAccess.AccessPath(path, DirectoryAccessMode.ReadWrite);
				var addonKind = sharedCtx?.AddonKind ?? _addonDetector.Detect(path, isFile: true, FileOperation.Edit);

				if (!File.Exists(fullPath))
				{
					ctx.Call.SetStatus(MaterialIconKind.FileAlert, $"**{path.MarkdownEscape()}**");
					ctx.Call.SetResult($"File '{path}' not found.");
					return ToolExecutionResult.Failed;
				}

				if (FileUtils.IsBinaryFile(fullPath))
				{
					ctx.Call.SetStatus(MaterialIconKind.FileAlert, $"**{path.MarkdownEscape()}**");
					ctx.Call.SetResult("Cannot apply diff to binary files.");
					return ToolExecutionResult.Failed;
				}

				var source = sharedCtx?.Source ?? TextFileContent.Read(fullPath!);
				var originalContent = sharedCtx?.OriginalContent ?? source.Text;
				var newContent = sharedCtx?.PreviewedContent;
				if (newContent == null)
				{
					var edited = Edit(originalContent, deleteLines, insertBeforeLine, insertText);

					if (edited.Item2 != null)
					{
						ctx.Call.SetStatus(MaterialIconKind.FileAlert, $"**{path.MarkdownEscape()}**");
						ctx.Call.SetResult(edited.Item2);
						return ToolExecutionResult.Failed;
					}

					newContent = edited.Item1!;
				}

				if (newContent == originalContent)
				{
					ctx.Call.SetStatus(MaterialIconKind.FileQuestion,
						$"**{path}** *({LocalizationManager.LocalizeStatic("tool.status.fs-apply_diff.changes_none")})*");
					ctx.Call.SetResult("No changes applied to the file.");
					return ToolExecutionResult.Succeeded;
				}

				var result = sharedCtx is null
					? BuildUnpreviewedResult(originalContent, newContent)
					: BuildDiffResult(sharedCtx);

				if (sharedCtx?.Approved == false ||
					(sharedCtx?.Approved == true && !result.AppliedDiff.HasGroups))
				{
					ctx.Call.SetStatus(MaterialIconKind.FileDiscard, $"**{path.MarkdownEscape()}**");
					ctx.Call.SetResult(result.RejectedDiff.HasGroups ?
						$"""
						User has rejected the changes, none has applied.
						[REJECTED CHANGES BY THE USER, THESE ARE NOT APPLIED]:
						{result.RejectedDiff}
						""" :
						"User has rejected the changes, none has applied.");
					return ToolExecutionResult.Succeeded;
				}

				await source.WriteAsync(fullPath!, result.NewContent, cancellationToken);
				_addonInvalidator.Invalidate(addonKind);

				var diff = result.AppliedDiff;
				var (removed, added) = diff.GetChangeCounts();
				var warning = source.GetDecodingWarning();
				var warningText = warning == null ? string.Empty : $"\n{warning}";

				ctx.Call.SetStatus(warning != null ? Material.Icons.MaterialIconKind.FileAlert : Material.Icons.MaterialIconKind.FileDocumentEdit,
					$"**{path.MarkdownEscape()}** *(-{removed} +{added})*");
				ctx.Call.SetResult(result.RejectedDiff.HasGroups ?
					$"""
					File edited successfully. *(-{removed} +{added})*
					[APPLIED CHANGES]:
					{diff}
					[REJECTED CHANGES BY THE USER, THESE ARE NOT APPLIED]:
					{result.RejectedDiff}{warningText}
					""" :
					$"""
					File edited successfully. *(-{removed} +{added})*
					[APPLIED CHANGES]:
					{diff}{warningText}
					""");
				return ToolExecutionResult.Succeeded;
			}
			catch (Exception ex)
			{
				ctx.Call.SetStatus(MaterialIconKind.FileAlert, $"**{path.MarkdownEscape()}**");
				ctx.Call.SetResult($"Error applying diff: {ex.Message}");
				return ToolExecutionResult.Failed;
			}
		}

		private static (string?, string?) Edit(string originalContent,
			string? deleteLines = null, string? insertBeforeLine = null, string? insertText = null)
		{
			int? _insertBeforeLine = null;
			if (insertBeforeLine != null)
			{
				if (int.TryParse(insertBeforeLine, out var ibl))
					_insertBeforeLine = ibl;
				else
					return (null, $"Invalid line number for insertion: {insertBeforeLine}.");
			}

			var lines = originalContent.Split(["\r\n", "\n", "\r"], StringSplitOptions.None).ToList();
			List<string> deletedContent;

			if (!string.IsNullOrEmpty(deleteLines))
			{
				var (startLine, endLine) = ParseLineRange(deleteLines);

				if (startLine < 1 || startLine > lines.Count)
					return (null, $"Start line {startLine} is out of range. File has {lines.Count} lines.");

				if (endLine < startLine)
					return (null, $"End line {endLine} must be greater than or equal to start line {startLine}");

				if (endLine > lines.Count)
					return (null, $"End line {endLine} is out of range. File has {lines.Count} lines.");
			}

			if (insertBeforeLine != null && insertText != null)
			{
				if (_insertBeforeLine < 1)
					return (null, $"Line number {insertBeforeLine} must be at least 1");

				if (_insertBeforeLine > lines.Count + 1)
					return (null,
						$"Line number {insertBeforeLine} is out of range. File has {lines.Count} lines. " +
						$"Max insert position is {lines.Count + 1}");
			}
			else if (insertBeforeLine != null && insertText == null && deleteLines == null)
			{
				return (null, "either insertText or deleteLines parameters are required when insertBeforeLine is specified");
			}
			else if (insertText != null && insertBeforeLine == null)
			{
				return (null, "insertBeforeLine parameter is required when insertText is specified");
			}

			if (!string.IsNullOrEmpty(deleteLines))
			{
				var (startLine, endLine) = ParseLineRange(deleteLines);

				deletedContent = lines.Skip(startLine - 1).Take(endLine - startLine + 1).ToList();
				insertText ??= string.Join('\n', deletedContent);

				int startIndex = startLine - 1;
				int countToRemove = endLine - startLine + 1;
				lines.RemoveRange(startIndex, countToRemove);

				if (_insertBeforeLine != null && _insertBeforeLine > startLine)
				{
					if (_insertBeforeLine < startLine + countToRemove)
					{
						_insertBeforeLine = startLine;
					}
					else
					{
						_insertBeforeLine -= countToRemove;
					}
				}
			}

			if (_insertBeforeLine != null && insertText != null)
			{
				var insertLinesList = insertText.Split(["\r\n", "\n", "\r"], StringSplitOptions.None).ToList();
				int insertPosition = _insertBeforeLine.Value - 1;
				lines.InsertRange(insertPosition, insertLinesList);
			}

			// The file's own line ending is restored on write; joining with the platform default
			// would rewrite every line of a file that simply uses a different one.
			return (string.Join('\n', lines), null);
		}

		private static (int startLine, int endLine) ParseLineRange(string lineRange)
		{
			if (string.IsNullOrEmpty(lineRange))
				throw new ArgumentException("Line range cannot be empty");

			var parts = lineRange.Split('-');

			if (parts.Length != 1 && parts.Length != 2)
				throw new ArgumentException($"Invalid line range format: {lineRange}. Expected format: 'exactLine' (e.g., '10') or 'start-end' (e.g., '15-45')");

			if (!int.TryParse(parts[0], out int startLine))
				throw new ArgumentException($"Invalid start line number: {parts[0]}");

			int endLine;
			if (parts.Length == 2)
			{
				if (!int.TryParse(parts[1], out endLine))
					throw new ArgumentException($"Invalid end line number: {parts[1]}");
			}
			else
			{
				endLine = startLine;
			}

			return (startLine, endLine);
		}
	}
}
