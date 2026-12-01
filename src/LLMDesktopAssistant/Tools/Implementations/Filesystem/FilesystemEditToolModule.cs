using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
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
	/// <summary>
	/// Universal file editing tool that applies a list of replacement patches to a text file.
	/// Supports plain text (with flexible whitespace matching and file-relative indentation) and
	/// regex patterns, refuses ambiguous patches, and writes the file back in its own encoding.
	/// </summary>
	[ToolModule]
	public class FilesystemEditToolModule : FileSystemEditBaseToolModule
	{
		private readonly IWorkingDirectoryAccessService _fileAccess;
		private readonly IAddonPathImpactDetector _addonDetector;
		private readonly IAddonManagerInvalidator _addonInvalidator;

		public FilesystemEditToolModule(IWorkingDirectoryAccessService fileAccess,
			IAddonPathImpactDetector addonDetector, IAddonManagerInvalidator addonInvalidator)
		{
			_fileAccess = fileAccess;
			_addonDetector = addonDetector;
			_addonInvalidator = addonInvalidator;

			AddTool(new ToolInitializationInfo
			{
				Executor = Edit,
				StreamingAnalyzer = EditStreaming,
				PreviewExecutor = EditPreview,
				Approval = InitializeEditApproval,
				Recomputer = EditRecompute,
				Name = "fs-edit",
				Description = """
					Edits a text file by applying a list of replacement patches.

					Every patch must be unambiguous:
					- `match` found more than once refuses the patch unless `isMultiEdit` is true;
					- `match` found nowhere is reported and skipped;
					- the other patches of the call are still applied.

					Matching is lenient: leading and trailing whitespace and common indentation of
					`match` are ignored, and the text before and after it on the matched lines is kept.

					Writing is relative, not verbatim: the whole replacement moves by one shift, and the
					rule does not depend on how many lines `match` has.

					- A patch copied out of the file - the second line of `replace` sitting where the second
					  matched file line sits - already carries the file's own columns and lands verbatim,
					  with no shift.
					- A patch that re-nests the matched block - a brace, a wrapper, a body line that moved
					  a level - is read as relative to the match: the first line of `replace` lands
					  where the match starts, and every other line keeps its offset from it.

						file:     \t\tif (x)
								  \t\t\tDo();
						match:    if (x)
								  \tDo();
						replace:  if (x)
								  {
								  \tDo();
								  }
						result:   \t\tif (x)
								  \t\t{
								  \t\t\tDo();
								  \t\t}

					In practice: to edit a block in place, copy it out of the file with its indentation
					and edit the copy; to write a block from scratch, start each line at column zero and
					the shift puts it under the match.

					An empty `replace` deletes: whole matched lines go away together with their line
					breaks, and no indentation is left where the block used to be.

					Regex mode (useRegex = true):
					- `match` is a .NET regular expression
					- `replace` is inserted verbatim, with $1, ${name}, $&, $$, etc.
					- use it when you need exact characters instead of a shape

					Examples:
					- Insert a line above an existing one:
						fs-edit(path: "file.cs", patches: [{ match: "Name = item,", replace: "Sync = A,\n\t\tName = item," }])
					- Replace every occurrence on purpose:
						fs-edit(path: "file.cs", patches: [{ match: "foo", replace: "bar", isMultiEdit: true }])
					- Delete a member:
						fs-edit(path: "file.cs", patches: [{ match: "public void Old() {\n\t\tBody();\n\t}" }])
					- Regex rename with a capture group:
						fs-edit(path: "file.cs", patches: [{ match: "class (\\w+)", replace: "class Renamed_$1", useRegex: true }])
					""",
				NameKey = Locale.GetKey("tool.name.fs-edit"),
				DescriptionKey = Locale.GetKey("tool.description.fs-edit"),
				CategoryKey = Locale.GetKey("tool.category.filesystem"),
				DefaultExpectedBehaviour = ToolBehaviour.FileEdit | ToolBehaviour.AccessOutsideWorkdir |
					ToolBehaviour.AddonPackEdit | ToolBehaviour.PromptEdit | ToolBehaviour.ScriptEdit,
				InitializedDecisions = ToolPolicyDecision.Approve | ToolPolicyDecision.Ask,
				SyncAnalyzer = FilesystemSynchronizationAnalyzer.AnalyzeFileWrite
			});
		}

		/// <summary>
		/// A single edit operation that replaces every occurrence of a match with a replacement text.
		/// </summary>
		public sealed class EditPatch
		{
			/// <summary>
			/// Gets or sets the text or regex pattern to search for.
			/// Can include multiple lines in plain text mode.
			/// </summary>
			[Required]
			[Description("The text or regex pattern to search for. Can include multiple lines in plain text mode.")]
			public required string match { get; init; }

			/// <summary>
			/// Gets or sets the replacement text. An empty string deletes the match.
			/// In regex mode standard replacement syntax is supported: $1, ${name}, $&, $$, etc.
			/// </summary>
			[Required]
			[Description("The replacement text. An empty string deletes the match. In regex mode supports $1, ${name}, $&, $$.")]
			public string replace { get; init; } = "";

			/// <summary>
			/// Gets or sets a value indicating whether <see cref="match"/> is a .NET regular expression.
			/// </summary>
			[DefaultValue(false)]
			[Description("If true, 'match' is treated as a .NET regular expression instead of plain text.")]
			public bool useRegex { get; init; } = false;

			/// <summary>
			/// Gets or sets a value indicating whether case is ignored when matching.
			/// </summary>
			[DefaultValue(false)]
			[Description("If true, case is ignored when matching.")]
			public bool ignoreCase { get; init; } = false;

			/// <summary>
			/// Gets or sets a value indicating whether case is ignored when matching.
			/// </summary>
			[DefaultValue(false)]
			[Description("If true, multiline mode is used when matching. This affects regex patterns only.")]
			public bool isRegexMultiline { get; init; } = false;

			/// <summary>
			/// Gets or sets a value indicating whether the patch may replace more than one occurrence.
			/// </summary>
			/// <remarks>
			/// A match found twice is ambiguous: the author either knows and wants both places changed,
			/// or made a match too short to be safe. Without this flag the patch is refused instead of
			/// silently changing a place nobody looked at.
			/// </remarks>
			[DefaultValue(false)]
			[Description("If true, every occurrence of 'match' is replaced. If false (default), a match found more than once refuses the patch.")]
			public bool isMultiEdit { get; init; } = false;
		}

		/// <summary>
		/// The outcome of one pass over the patch list.
		/// </summary>
		/// <param name="Content">The content after every patch that landed.</param>
		/// <param name="Errors">The patches that were not applied, each with the reason.</param>
		/// <param name="Applied">The patches that landed, each with its occurrence count.</param>
		private sealed record PatchRun(string Content, List<string> Errors, List<string> Applied);

		private string? CheckArgs(string path, string? fullPath, List<EditPatch> patches)
		{
			if (fullPath == null)
				return $"Access outside working directory is not allowed: {path}";

			if (!File.Exists(fullPath))
				return $"File not found: {path}";

			if (patches == null || patches.Count == 0)
				return "'patches' parameter cannot be empty.";

			foreach (var patch in patches)
			{
				if (string.IsNullOrWhiteSpace(patch.match))
					return "'patches[].match' cannot be empty.";
			}

			return null;
		}

		private sealed class FSWriteSharedContext : DiffSharedContext
		{
			public IReadOnlyList<string> PatchErrors { get; init; } = [];

			public IReadOnlyList<string> AppliedPatches { get; init; } = [];
		}

		private StreamingToolAnalysisResult EditStreaming(
			IToolExecutionContext ctx,
			string? path)
		{
			path ??= "?";
			ctx.Call.SetStatus(MaterialIconKind.FileDocumentEdit, $"**{path.MarkdownEscape()}**");
			return StreamingToolAnalysisResult.Continue;
		}

		/// <summary>
		/// Recomputes the edit from the current arguments: the file as preview reads it, the patched content,
		/// the diff and the card. Runs before preview and after every argument substitution.
		/// </summary>
		/// <param name="ctx">The invocation whose arguments changed.</param>
		/// <param name="path">The file to edit.</param>
		/// <param name="patches">The patches to apply.</param>
		/// <param name="tabSize">The number of columns a tab occupies.</param>
		/// <param name="cancellationToken">Cancellation of the invocation.</param>
		private void EditRecompute(
			IToolExecutionContext ctx,
			string path,
			List<EditPatch> patches,
			int tabSize,
			CancellationToken cancellationToken)
		{
			var fullPath = _fileAccess.CheckedAccessPath(path, DirectoryAccessMode.ReadWrite, out var isAccessed);
			var addonKind = _addonDetector.Detect(path, isFile: true, FileOperation.Edit);

			var accessBehaviour = (!isAccessed ? ToolBehaviour.AccessOutsideWorkdir : ToolBehaviour.None) |
				AddonKindToolBehaviourConverter.Convert(addonKind);
			ctx.Call.ExpectedBehaviour = accessBehaviour;

			var error = CheckArgs(path, fullPath, patches);
			if (error != null)
			{
				ctx.SharedContext = new FSWriteSharedContext { Interrupt = false };
				ctx.Call.SetStatus(MaterialIconKind.FileAlert, $"**{path.MarkdownEscape()}**");
				ctx.Call.SetResult(error);
				return;
			}

			var source = TextFileContent.Read(fullPath!);
			var originalContent = source.Text;
			var run = ApplyPatches(originalContent, patches, tabSize, cancellationToken);

			if (run.Content == originalContent)
			{
				ctx.SharedContext = new FSWriteSharedContext
				{
					Path = fullPath!,
					AddonKind = addonKind,
					Source = source,
					OriginalContent = originalContent,
					PreviewedContent = originalContent,
					FullDiff = EmptyDiff(),
					PatchErrors = run.Errors,
					AppliedPatches = run.Applied,
					Interrupt = true
				};

				ctx.Call.SetStatus(MaterialIconKind.FileQuestion,
					LocalizationManager.LocalizeStaticFormat("tool.status.fs-edit.changes_none", $"**{path}**"));
				ctx.Call.SetResult(DescribeNoChange(run));
				return;
			}

			var (diffView, fullDiff) = PrepareDiff(ctx, path, originalContent, run.Content);
			ctx.SharedContext = new FSWriteSharedContext
			{
				Path = fullPath!,
				AddonKind = addonKind,
				Source = source,
				OriginalContent = originalContent,
				PreviewedContent = run.Content,
				FullDiff = fullDiff,
				DiffView = diffView,
				PatchErrors = run.Errors,
				AppliedPatches = run.Applied
			};

			ctx.Call.ExpectedBehaviour = ToolBehaviour.FileEdit | accessBehaviour;
			ctx.Call.SetStatus(MaterialIconKind.FileDocumentEdit, $"**{path.MarkdownEscape()}**");
		}

		private PreviewToolExecutionResult EditPreview(
			IToolExecutionContext ctx,
			[SharedContext] FSWriteSharedContext sharedCtx)
		{
			if (sharedCtx.Interrupt is { } interrupt)
				return new PreviewToolExecutionResult { InterruptingSuccess = interrupt };

			return new PreviewToolExecutionResult
			{
				InitializedDecisions = ctx.RunningInUi ? null : ToolPolicyDecision.None
			};
		}

		private static Task<ToolApprovalContext?> InitializeEditApproval(
			IToolExecutionContext ctx,
			[SharedContext] FSWriteSharedContext? sharedCtx,
			CancellationToken cancellationToken) =>
			InitializeDiffApprovalAsync(ctx, sharedCtx, cancellationToken);

		private async Task<ToolExecutionResult> Edit(
			[SharedContext] FSWriteSharedContext? sharedCtx,
			IToolExecutionContext ctx,
			CancellationToken cancellationToken,
			[Description("The path to the file to edit.")]
			[MainArgument] [PathArgument(File = true, Directory = false)] string path,
			[Description("The list of patches to apply. Each patch replaces its match, and only if that match is unambiguous.")]
			List<EditPatch> patches,
			[Description("The number of columns a tab character occupies when measuring indentation (default: 4).")]
			int tabSize = 4)
		{
			try
			{
				var fullPath = sharedCtx?.Path ?? _fileAccess.AccessPath(path, DirectoryAccessMode.ReadWrite);
				var addonKind = sharedCtx?.AddonKind ?? _addonDetector.Detect(path, isFile: true, FileOperation.Edit);
				var error = CheckArgs(path, fullPath, patches);

				if (error != null)
				{
					ctx.Call.SetStatus(MaterialIconKind.FileAlert, $"**{path.MarkdownEscape()}**");
					ctx.Call.SetResult(error);
					return ToolExecutionResult.Failed;
				}

				var source = sharedCtx?.Source ?? TextFileContent.Read(fullPath!);
				var originalContent = sharedCtx?.OriginalContent ?? source.Text;
				var newContent = sharedCtx?.PreviewedContent;
				IReadOnlyList<string> patchErrors = sharedCtx?.PatchErrors ?? [];
				IReadOnlyList<string> appliedPatches = sharedCtx?.AppliedPatches ?? [];
				if (newContent == null)
				{
					var run = ApplyPatches(originalContent, patches, tabSize, cancellationToken);
					newContent = run.Content;
					patchErrors = run.Errors;
					appliedPatches = run.Applied;
				}

				if (newContent == originalContent)
				{
					ctx.Call.SetStatus(MaterialIconKind.FileQuestion,
						LocalizationManager.LocalizeStaticFormat("tool.status.fs-edit.changes_none", $"**{path}**"));
					ctx.Call.SetResult(DescribeNoChange(patchErrors, appliedPatches));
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

				ctx.Call.SetStatus(warning != null ? MaterialIconKind.FileAlert : MaterialIconKind.FileDocumentEdit,
					$"**{path.MarkdownEscape()}** *(-{removed} +{added})*");
				ctx.Call.SetResult(BuildReport(removed, added, diff, result.RejectedDiff, patchErrors, appliedPatches, warning));
				return ToolExecutionResult.Succeeded;
			}
			catch (OperationCanceledException)
			{
				ctx.Call.SetStatus(MaterialIconKind.FileQuestion, $"**{path.MarkdownEscape()}**");
				ctx.Call.SetResult("Edit operation was cancelled.");
				return ToolExecutionResult.Failed;
			}
			catch (Exception ex)
			{
				ctx.Call.SetStatus(MaterialIconKind.FileAlert, $"**{path.MarkdownEscape()}**");
				ctx.Call.SetResult($"Error editing file: {ex.Message}");
				return ToolExecutionResult.Failed;
			}
		}

		/// <summary>
		/// Builds the model-facing report: what landed, what did not and why, the diff, and the
		/// encoding warning when the file could not be decoded cleanly.
		/// </summary>
		private static string BuildReport(
			int removed,
			int added,
			HunkGroups diff,
			HunkGroups rejectedDiff,
			IReadOnlyList<string> patchErrors,
			IReadOnlyList<string> appliedPatches,
			string? warning)
		{
			var report = new System.Text.StringBuilder();
			report.Append($"File edited successfully. *(-{removed} +{added})*");

			AppendSection(report, "[PATCHES APPLIED]:", appliedPatches);
			report.AppendLine();
			report.AppendLine("[APPLIED CHANGES]:");
			report.AppendLine(diff.ToString());

			if (rejectedDiff.HasGroups)
			{
				report.AppendLine("[REJECTED CHANGES BY THE USER, THESE ARE NOT APPLIED]:");
				report.AppendLine(rejectedDiff.ToString());
			}

			AppendSection(report, "[NOT APPLIED PATCHES]:", patchErrors);

			if (warning != null)
				report.AppendLine(warning);

			return report.ToString();
		}

		private static void AppendSection(System.Text.StringBuilder report, string title, IReadOnlyList<string> lines)
		{
			if (lines.Count == 0)
				return;

			report.AppendLine();
			report.AppendLine(title);
			foreach (var line in lines)
				report.AppendLine(line);
		}

		private static string DescribeNoChange(PatchRun run)
			=> DescribeNoChange(run.Errors, run.Applied);

		private static string DescribeNoChange(IReadOnlyList<string> errors, IReadOnlyList<string> applied)
		{
			if (errors.Count > 0)
				return $"No changes were made to the file.\n{string.Join("\n", errors)}";

			if (applied.Count > 0)
				return $"No changes were made to the file.\n{string.Join("\n", applied)}";

			return "No changes were made to the file. The specified matches were not found.";
		}

		private static PatchRun ApplyPatches(
			string content,
			List<EditPatch> patches,
			int tabSize,
			CancellationToken cancellationToken)
		{
			var errors = new List<string>();
			var applied = new List<string>();
			var current = content;

			for (var i = 0; i < patches.Count; i++)
			{
				cancellationToken.ThrowIfCancellationRequested();

				var patch = patches[i];
				var label = $"Patch #{i + 1} (match: \"{patch.match}\")";

				if (patch.useRegex)
				{
					Regex regex;
					try
					{
						regex = new Regex(patch.match, RegexOptions.Compiled
							| (patch.ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None)
							| (patch.isRegexMultiline ? RegexOptions.Multiline : RegexOptions.None));
					}
					catch (ArgumentException ex)
					{
						errors.Add($"{label}: invalid pattern: {ex.Message}");
						continue;
					}

					var count = regex.Matches(current).Count;
					if (IsRefused(label, count, patch, errors))
						continue;

					current = regex.Replace(current, patch.replace);
					applied.Add($"{label}: {DescribeOccurrences(count)} replaced.");
					continue;
				}

				var application = FilePatchedReplacer.Replace(current, patch.match, patch.replace, tabSize, patch.ignoreCase);
				if (IsRefused(label, application.Occurrences, patch, errors))
					continue;

				current = application.Content!;
				applied.Add($"{label}: {DescribeOccurrences(application.Occurrences)} replaced.");
			}

			return new PatchRun(current, errors, applied);
		}

		/// <summary>
		/// Decides whether a patch must be refused and records why. A match found more than once is
		/// ambiguous, so it lands only when the model asked for every occurrence explicitly.
		/// </summary>
		private static bool IsRefused(string label, int occurrences, EditPatch patch, List<string> errors)
		{
			if (occurrences == 0)
			{
				errors.Add($"{label}: no occurrences found.");
				return true;
			}

			if (occurrences > 1 && !patch.isMultiEdit)
			{
				errors.Add($"{label}: found {occurrences} occurrences, isMultiEdit is not set.");
				return true;
			}

			return false;
		}

		private static string DescribeOccurrences(int count)
			=> count == 1 ? "1 occurrence" : $"{count} occurrences";
	}
}
