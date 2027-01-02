using System.ComponentModel;
using System.Text;
using System.Text.Json.Nodes;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Settings;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Executors;
using LLMDesktopAssistant.Tools.Execution.Support;
using LLMDesktopAssistant.Utils;
using LLMDesktopAssistant.Utils.Files;
using LLMDesktopAssistant.Utils.Patterns;
using Material.Icons;

namespace LLMDesktopAssistant.Tools.Implementations.Filesystem
{
	/// <summary>
	/// Tool module that searches file contents with a regular expression. The path names a directory
	/// (or one file), the include glob selects the files inside it, and the walk prunes directories by
	/// name before anything is opened.
	/// </summary>
	[ToolModule]
	public class FilesystemGrepToolModule : ToolModule
	{
		private const string defaultInclude = "**/*";
		private const int progressFileInterval = 16;

		private readonly IWorkingDirectoryAccessService _fileAccess;

		public FilesystemGrepToolModule(IWorkingDirectoryAccessService fileAccess)
		{
			_fileAccess = fileAccess;

			AddTool(new ToolInitializationInfo
			{
				Executor = Grep,
				StreamingAnalyzer = AnalyzePath,
				Recomputer = AnalyzePath,
				SyncAnalyzer = FilesystemSynchronizationAnalyzer.AnalyzePathRead,
				Icon = MaterialIconKind.FileSearch,
				Name = "fs-grep",
				Description = """
					Searches file contents for a regular expression.
					'path' names a directory, or one file; inside a directory the 'include' glob selects the files (default '**/*').
					'ignore' prunes directory names while walking (default: VCS, IDE state, caches, build output); 'exclude' drops files by a path glob.
					'fixedStrings' searches a literal, 'wholeWord' requires word boundaries, 'onlyMatching' returns just the matched text.
					Binary files are never searched and files over 'maxFileSize' megabytes are skipped.
					Use this tool with care, as it can be slow and resource-intensive.
					""",
				NameKey = Locale.GetKey("tool.name.fs-grep"),
				DescriptionKey = Locale.GetKey("tool.description.fs-grep"),
				CategoryKey = Locale.GetKey("tool.category.filesystem"),
				CategoryIcon = MaterialIconKind.FolderCog,
				DefaultExpectedBehaviour = ToolBehaviour.FileRead,
				PossibleBehaviour = ToolBehaviour.FileRead | ToolBehaviour.DirectoryRead |
					ToolBehaviour.AccessOutsideWorkdir
			});
		}

		/// <summary>
		/// The path resolution both the status and the gate are built from.
		/// </summary>
		private sealed class GrepContext
		{
			public required string FullPath { get; init; }
			public required bool IsDirectory { get; init; }
			public required bool IsAccessed { get; init; }
		}

		/// <summary>
		/// Streaming states what the arguments already show; recompute additionally resolves the path
		/// and derives the behaviours from it, because a directory read is not implied by the tool itself.
		/// </summary>
		private object? AnalyzePath(ToolMethodCapability capability, IToolExecutionContext ctx,
			string? path, string? pattern, string? include)
		{
			var title = BuildTitle(path, pattern, include);

			if (capability == ToolMethodCapability.Streaming)
			{
				ctx.Call.SetStatusTitle(title);
				return StreamingToolAnalysisResult.Continue;
			}

			if (path is null)
				return null;

			try
			{
				var fullPath = _fileAccess.CheckedAccessPath(path, DirectoryAccessMode.Read, out var isAccessed);
				var isDirectory = Directory.Exists(fullPath);

				ctx.SharedContext = new GrepContext
				{
					FullPath = fullPath,
					IsDirectory = isDirectory,
					IsAccessed = isAccessed,
				};

				var flags = (isDirectory ? ToolBehaviour.DirectoryRead : ToolBehaviour.None)
					| (!isAccessed ? ToolBehaviour.AccessOutsideWorkdir : ToolBehaviour.None);

				ctx.Call.ExpectedBehaviour = ctx.DeclaredBehaviour.With(flags);
				ctx.Call.SetStatusTitle(title);
			}
			catch (Exception)
			{
				ctx.Call.SetStatusTitle(title);
			}

			return null;
		}

		private async Task<ToolExecutionResult> Grep(
			IToolExecutionContext ctx,
			[SharedContext] GrepContext? context,
			[Description("A directory to search, or a single file. Inside a directory the 'include' glob selects the files.")]
			[MainArgument] [PathArgument(File = true, Directory = true)] string path,
			[Description("The .NET regex pattern to search for, or a literal string when 'fixedStrings' is true.")]
			string pattern,
			[Description("A GLOB selecting the files inside 'path', relative to it. Use pattern like '**/*.{ext}' for RECURSIVE search and '*.{ext}' for NON-recursive.")]
			string include = defaultInclude,
			[Description("Path globs, relative to 'path', whose files are skipped, e.g. '**/Generated/**'.")]
			string[]? exclude = null,
			[Description("Names or single-segment patterns of directories to skip while walking. The default set covers VCS, IDE state, caches and build output. Pass an empty array to walk everything.")]
			string[]? ignore = null,
			[Description("Treat 'pattern' as a literal string instead of a regular expression.")]
			bool fixedStrings = false,
			[Description("Match whole words only.")]
			bool wholeWord = false,
			[Description("Whether to ignore case when searching for the pattern.")]
			bool ignoreCase = false,
			[Description("Files larger than this many megabytes are skipped. Use 0 for no limit.")]
			int maxFileSize = 2,
			[Description("Return only the matched text instead of the whole line.")]
			bool onlyMatching = false,
			[Description("The number of lines to include before each match.")]
			int beforeContext = 0,
			[Description("The number of lines to include after each match.")]
			int afterContext = 0,
			[Description("The maximum length of each returned line. Use 0 for no truncation.")]
			int maxLineLength = 500,
			[Description("The maximum number of matching files. Use 0 for no limit.")]
			int limitFiles = 50,
			[Description("The maximum number of matching lines per file. Use 0 for no limit.")]
			int limitLinesPerFile = 30,
			CancellationToken cancellationToken = default)
		{
			var title = BuildTitle(path, pattern, include);

			try
			{
				var options = BuildOptions(pattern, exclude, ignore, fixedStrings, wholeWord, ignoreCase,
					maxFileSize, onlyMatching, beforeContext, afterContext, maxLineLength, limitFiles,
					limitLinesPerFile);

				var fullPath = context?.FullPath
					?? _fileAccess.CheckedAccessPath(path, DirectoryAccessMode.Read, out _);

				var workingDirectory = _fileAccess.GetWorkingDirectory();
				ReportScanning(ctx, title, 0, 0);

				var result = await Task.Run(() =>
				{
					if (File.Exists(fullPath))
						return GrepSearch.SearchFile(fullPath, workingDirectory, options,
							file => AppendFile(ctx, file, onlyMatching), cancellationToken);

					if (!Directory.Exists(fullPath))
						return null;

					var search = GlobSearch.From(include, fullPath, GlobPathMatcher.DefaultOptions);

					// The include prefix can move the walk anywhere, so the root gets checked, not the path.
					var root = _fileAccess.CheckedAccessPath(search.Root, DirectoryAccessMode.Read, out _);
					search = search.WithRoot(root);

					var lastMatched = -1;

					return GrepSearch.Search(search, options, workingDirectory,
						file => AppendFile(ctx, file, onlyMatching),
						progress =>
						{
							if (progress.MatchedFiles == lastMatched &&
								progress.ScannedFiles % progressFileInterval != 0)
								return;

							lastMatched = progress.MatchedFiles;
							ReportScanning(ctx, title, progress.ScannedFiles, progress.MatchCount);
						},
						cancellationToken);
				}, cancellationToken);

				if (result is null)
				{
					ctx.Call.SetStatus(MaterialIconKind.FileQuestion,
						Locale.Format("tool.status.fs-grep.missing", title));
					ctx.Call.SetResult($"Path not found: {path}");
					return ToolExecutionResult.Failed;
				}

				if (result.Files.Count == 0)
				{
					ctx.Call.SetResult(result.ScannedFiles == 1
						? "No matches found in 1 file."
						: $"No matches found across {result.ScannedFiles} files.");
				}

				AppendLimits(ctx, result);

				if (result.Files.Count > 0)
					ctx.Call.AppendResultLine(
						$"(scanned {result.ScannedFiles} files, {result.Files.Count} matching files, {result.MatchCount} matches)");

				if (!string.IsNullOrEmpty(include) && include != defaultInclude && !include.Contains("**"))
					ctx.Call.AppendResultLine(
						$"Note: include '{include}' has no '**', so it only matches the top directory. Use '**/{include}' to search recursively.");

				ctx.Call.SetStructuredResult(BuildStructuredResult(result));

				var found = result.MatchCount > 0;
				ctx.Call.SetStatus(found ? MaterialIconKind.FileCheck : MaterialIconKind.FileQuestion,
					title + " " + Locale.Format("tool.status.fs-grep.completed", result.Files.Count, result.MatchCount));

				return ToolExecutionResult.Succeeded;
			}
			catch (OperationCanceledException)
			{
				ctx.Call.AppendResultLine("Search cancelled.");
				return ToolExecutionResult.Failed;
			}
			catch (GlobException exception)
			{
				ctx.Call.SetStatus(MaterialIconKind.FileDocumentError,
					Locale.Format("tool.status.fs-grep.failed", title));
				ctx.Call.SetResult(exception.Message);
				return ToolExecutionResult.Failed;
			}
			catch (ArgumentException exception)
			{
				ctx.Call.SetStatus(MaterialIconKind.FileDocumentError,
					Locale.Format("tool.status.fs-grep.failed", title));
				ctx.Call.SetResult($"Invalid pattern: {exception.Message}");
				return ToolExecutionResult.Failed;
			}
			catch (Exception exception)
			{
				ctx.Call.SetStatus(MaterialIconKind.FileDocumentError,
					Locale.Format("tool.status.fs-grep.failed", title));
				ctx.Call.SetResult($"Grep error: {exception.Message}");
				return ToolExecutionResult.Failed;
			}
		}

		/// <summary>
		/// Builds the option set from the arguments, clamping the values a model can get wrong instead
		/// of failing the call over them.
		/// </summary>
		private static GrepOptions BuildOptions(string pattern, string[]? exclude, string[]? ignore,
			bool fixedStrings, bool wholeWord, bool ignoreCase, int maxFileSize, bool onlyMatching,
			int beforeContext, int afterContext, int maxLineLength, int limitFiles, int limitLinesPerFile)
		{
			return new GrepOptions
			{
				Pattern = pattern,
				FixedStrings = fixedStrings,
				WholeWord = wholeWord,
				IgnoreCase = ignoreCase,
				OnlyMatching = onlyMatching,
				BeforeContext = Math.Max(0, beforeContext),
				AfterContext = Math.Max(0, afterContext),
				MaxLineLength = Math.Max(0, maxLineLength),
				MaxFileSizeBytes = Math.Max(0, maxFileSize) * 1024L * 1024L,
				LimitFiles = Math.Max(0, limitFiles),
				LimitLinesPerFile = Math.Max(0, limitLinesPerFile),
				Exclude = exclude is null
					? []
					: [.. exclude.Select(pattern => GlobPattern.Parse(pattern, GlobPathMatcher.DefaultOptions))],
				Ignore = ignore is null
					? GlobTextSet.DefaultIgnore
					: GlobTextSet.ParseNames(ignore, GlobCase.PlatformDefault),
			};
		}

		/// <summary>
		/// Appends one file the moment the search produced it, keeping the result readable while the walk
		/// is still running: a file is the unit the output is grouped by, so it is also the unit of streaming.
		/// </summary>
		private static void AppendFile(IToolExecutionContext ctx, GrepFileMatch file, bool onlyMatching)
		{
			var block = new StringBuilder();
			block.Append("--- ").Append(file.RelativePath).Append(" ---");

			foreach (var line in file.Lines)
			{
				// A match is shown as the matched text only when the caller asked for that; the
				// structured model keeps the whole line either way.
				var text = onlyMatching && line.Match is not null ? line.Match : line.Text;

				block.AppendLine()
					.Append(line.Number)
					.Append(line.IsContext ? "- " : ": ")
					.Append(text);

				if (line.IsTruncated)
					block.Append("...");
			}

			if (!string.IsNullOrEmpty(ctx.Call.ResultContent))
				ctx.Call.AppendResultLine(string.Empty);

			ctx.Call.AppendResultLine(block.ToString());
		}

		/// <summary>
		/// A silent cut reads as "nothing else was there", so the limits and the skipped files are named
		/// after the results instead of only living in the structured payload.
		/// </summary>
		private static void AppendLimits(IToolExecutionContext ctx, GrepResult result)
		{
			if (result.Truncated)
				ctx.Call.AppendResultLine("(results truncated by the configured limits)");

			var skipped = new List<string>();

			if (result.SkippedBinaryFiles > 0)
				skipped.Add($"{result.SkippedBinaryFiles} binary");

			if (result.SkippedLargeFiles > 0)
				skipped.Add($"{result.SkippedLargeFiles} over the size limit");

			if (result.UnreadableFiles > 0)
				skipped.Add($"{result.UnreadableFiles} unreadable");

			if (skipped.Count > 0)
				ctx.Call.AppendResultLine($"(skipped {string.Join(", ", skipped)} files)");
		}

		private static void ReportScanning(IToolExecutionContext ctx, string title, int scanned, int matches)
		{
			ctx.Call.SetStatus(MaterialIconKind.FileSearch,
				title + " " + Locale.Format("tool.status.fs-grep.scanning", scanned, matches));
		}

		/// <summary>
		/// The message is built from what the arguments already show, so a partial call still reads.
		/// </summary>
		private static string BuildTitle(string? path, string? pattern, string? include)
		{
			var safePath = (path ?? "?").MarkupEscape();

			if (pattern is null)
				return Locale.Format("tool.status.fs-grep.title_path", safePath);

			var safePattern = pattern.MarkupEscape();

			return !string.IsNullOrEmpty(include) && include != defaultInclude
				? Locale.Format("tool.status.fs-grep.title_include", safePath, include.MarkupEscape(), safePattern)
				: Locale.Format("tool.status.fs-grep.title", safePath, safePattern);
		}

		/// <summary>
		/// The same model the chat result is rendered from, for callers that consume tools
		/// programmatically instead of reading the text.
		/// </summary>
		private static JsonNode BuildStructuredResult(GrepResult result)
		{
			var files = new JsonArray();

			foreach (var file in result.Files)
			{
				var lines = new JsonArray();

				foreach (var line in file.Lines)
				{
					var node = new JsonObject
					{
						["line"] = line.Number,
						["text"] = line.Text,
						["isContext"] = line.IsContext,
						["isTruncated"] = line.IsTruncated,
					};

					if (!line.IsContext && line.Column is { } column)
					{
						node["column"] = column;
						node["match"] = line.Match;
					}

					lines.Add(node);
				}

				files.Add(new JsonObject
				{
					["path"] = file.FullPath,
					["relative"] = file.RelativePath,
					["matches"] = file.MatchCount,
					["truncated"] = file.Truncated,
					["lines"] = lines,
				});
			}

			return new JsonObject
			{
				["files"] = files,
				["scannedFiles"] = result.ScannedFiles,
				["matches"] = result.MatchCount,
				["contextLines"] = result.ContextLineCount,
				["truncated"] = result.Truncated,
				["skippedBinary"] = result.SkippedBinaryFiles,
				["skippedLarge"] = result.SkippedLargeFiles,
				["skippedUnreadable"] = result.UnreadableFiles,
			};
		}
	}
}
