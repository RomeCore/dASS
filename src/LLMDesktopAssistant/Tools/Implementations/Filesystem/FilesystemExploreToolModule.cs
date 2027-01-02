using System.ComponentModel;
using System.Text;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Settings;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Support;
using LLMDesktopAssistant.Utils;
using LLMDesktopAssistant.Utils.Files;
using LLMDesktopAssistant.Utils.Patterns;
using Material.Icons;

namespace LLMDesktopAssistant.Tools.Implementations.Filesystem
{
	[ToolModule]
	public class FilesystemExploreToolModule : ToolModule
	{
		private const int DefaultLinesToDisplay = 500;
		private const int DefaultCharactersPerLineToDisplay = 2000;

		private readonly IWorkingDirectoryAccessService _fileAccess;

		public FilesystemExploreToolModule(IWorkingDirectoryAccessService fileAccess)
		{
			_fileAccess = fileAccess;

			AddTool(new ToolInitializationInfo
			{
				Executor = Explore,
				StreamingAnalyzer = ExploreStreaming,
				PreviewExecutor = ExplorePreview,
				SyncAnalyzer = FilesystemSynchronizationAnalyzer.AnalyzePathRead,
				Name = "fs-read_entry",
				Aliases = ["fs-read_file", "read_file", "fs-read_directory", "read_directory"],
				Description = """
					The universal tool for exploring the filesystem. It can list directories and read files line by line.
					If directory exists under the specified path, it will list all files and directories in that directory.
					If file exists, it will read the content of the file by lines (automatically selects 1-200 lines).
					If both exists, it will do both actions.
					""",
				NameKey = Locale.GetKey("tool.name.fs-read_entry"),
				DescriptionKey = Locale.GetKey("tool.description.fs-read_entry"),
				CategoryKey = Locale.GetKey("tool.category.filesystem"),
				CategoryIcon = MaterialIconKind.FolderCog,
				DefaultExpectedBehaviour = ToolBehaviour.FileRead | ToolBehaviour.DirectoryRead | ToolBehaviour.AccessOutsideWorkdir
			});
		}

		private StreamingToolAnalysisResult ExploreStreaming(
			IToolExecutionContext ctx,
			string? path)
		{
			path ??= "?";
			ctx.Call.SetStatus(MaterialIconKind.File, $"**{path.MarkupEscape()}**");
			return StreamingToolAnalysisResult.Continue;
		}

		private PreviewToolExecutionResult? ExplorePreview(IToolExecutionContext ctx, string path,
			[SharedContext] out string? fullPath,
			int startLine = 0, int endLine = 0, int maxLineLength = 0,
			[Inject] DetectSecretsSharp.Core.Scanner scanner = default!)
		{
			try
			{
				fullPath = _fileAccess.CheckedAccessPath(path, DirectoryAccessMode.Read, out var isAccessed);
				var entryName = Path.GetFileName(fullPath);

				bool fileExists = File.Exists(fullPath);
				bool directoryExists = Directory.Exists(fullPath);

				if (fileExists)
				{
					if (startLine < 1)
						startLine = 1;
					if (endLine < startLine)
						endLine = startLine + DefaultLinesToDisplay - 1;
					if (maxLineLength <= 0)
						maxLineLength = DefaultCharactersPerLineToDisplay;

					var (lines, totalLines) = FileUtils.ReadLinesChunk(
						fullPath,
						startLine,
						endLine - startLine + 1,
						maxLineLength,
						withLineNumbers: false);

					var secrets = scanner.ScanLines(lines, filename: entryName, verify: false);

					/*
					var sw = new Stopwatch();
					sw.Start();
					var secrets = scanner.ScanLines(lines, filename: displayEntryName, verify: false);
					var elapsedTime = sw.Elapsed.TotalMilliseconds;
					var timePerLine = elapsedTime / lines.Count;
					Log.Information("Scanned {Lines} lines in {TotalTime:0.00} ms, time per line: {TimePerLine:0.00} ms, detectors count: {DetectorCount}", lines.Count, elapsedTime, timePerLine, scanner.Detectors.Count);
					*/

					if (secrets.HasSecrets)
					{
						ctx.Call.SetStatus(directoryExists ? MaterialIconKind.FileEye : MaterialIconKind.FileCode,
							Locale.Format("tool.status.fs-read_entry.secrets", $"**{path.MarkupEscape()}**"));

						return new PreviewToolExecutionResult
						{
							ExpectedBehaviour = ToolBehaviour.ReadSecrets | ToolBehaviour.FileRead |
								(directoryExists ? ToolBehaviour.DirectoryRead : 0) |
								(!isAccessed ? ToolBehaviour.AccessOutsideWorkdir : ToolBehaviour.None)
						};
					}

					ctx.Call.SetStatus(directoryExists ? MaterialIconKind.FileEye : MaterialIconKind.FileCode, $"**{path.MarkupEscape()}**");

					return new PreviewToolExecutionResult
					{
						ExpectedBehaviour = ToolBehaviour.FileRead |
							(directoryExists ? ToolBehaviour.DirectoryRead : 0) |
							(!isAccessed ? ToolBehaviour.AccessOutsideWorkdir : ToolBehaviour.None)
					};
				}

				if (directoryExists)
				{
					ctx.Call.SetStatus(MaterialIconKind.Folder, $"**{path.MarkupEscape()}**");

					return new PreviewToolExecutionResult
					{
						ExpectedBehaviour = ToolBehaviour.DirectoryRead |
							(!isAccessed ? ToolBehaviour.AccessOutsideWorkdir : ToolBehaviour.None)
					};
				}

				ctx.Call.SetStatus(MaterialIconKind.FileTextError, $"**{path.MarkupEscape()}**");
				ctx.Call.SetResult($"No such file or directory found: '{path}'.");

				return new PreviewToolExecutionResult
				{
					ExpectedBehaviour = !isAccessed ? ToolBehaviour.AccessOutsideWorkdir : ToolBehaviour.None,
					InterruptingSuccess = false
				};
			}
			catch (Exception ex)
			{
				fullPath = null;
				ctx.Call.SetResult($"Error reading file: {ex.Message}");

				return new PreviewToolExecutionResult
				{
					InterruptingSuccess = false
				};
			}
		}

		private async Task<ToolExecutionResult> Explore(
			IToolExecutionContext ctx,
			[Description("The path of the entry to read. Leave empty to read the current working directory.")]
			[MainArgument] [PathArgument] string path, [SharedContext] string? fullPath,
			[Description("The 1-based index of the first line to read. Only for files.")]
			int startLine = 0,
			[Description("The 1-based index of the last line to read. Only for files.")]
			int endLine = 0,
			[Description("The maximum length of each line to read. Only for files.")]
			int maxLineLength = 0,
			[Description("Whether to include line numbers before every line in format '   1: *line content*'. Only for files.")]
			bool showLineNumbers = false,
			[Description("The maximum depth of directories to include in the listing. 1 = current directory only. Only for directories.")]
			int maxDepth = 2,
			[Description("The number of entries to skip before starting the list. Only for directories.")]
			int offset = 0,
			[Description("The maximum number of filesystem entries to return. Only for directories.")]
			int maxEntries = 500,
			[Description("Names or single-segment patterns of entries to skip. A matching directory is not descended into. Examples: ['.git', 'obj'], ['.*']. Only for directories.")]
			[DefaultValue(new string[]{ ".git", Directories.WorkingHome })]
			string[]? ignoreDirectories = null)
		{
			ctx.Call.SetStatus(MaterialIconKind.FileEye, $"**{path.MarkupEscape()}**");

			return await Task.Run(() =>
			{
				try
				{
					fullPath ??= _fileAccess.AccessPath(path, DirectoryAccessMode.Read);
					var entryName = Path.GetFileName(fullPath);

					bool fileExists = File.Exists(fullPath);
					bool directoryExists = Directory.Exists(fullPath);
					bool anyExists = fileExists || directoryExists;

					var sb = new StringBuilder();
					if (fileExists)
					{
						if (startLine < 1)
							startLine = 1;
						if (endLine < startLine)
							endLine = startLine + DefaultLinesToDisplay - 1;
						if (maxLineLength <= 0)
							maxLineLength = DefaultCharactersPerLineToDisplay;

						var (lines, totalLines) = FileUtils.ReadLinesChunk(
							fullPath,
							startLine,
							endLine - startLine + 1,
							maxLineLength,
							showLineNumbers);
						var endShown = startLine + lines.Count - 1;

						if (directoryExists)
						{
							ctx.Call.SetStatus(MaterialIconKind.FolderEye, $"**{path.MarkupEscape()}**");
						}
						else
						{
							ctx.Call.SetStatus(MaterialIconKind.FileEye, endShown == totalLines ?
								(startLine == 1 ? $"**{path.MarkupEscape()}**" : $"**{path.MarkupEscape()}** *({startLine}~{endShown})*") :
								$"**{path.MarkupEscape()}** *({startLine}~{endShown} / {totalLines})*");
						}

						if (lines.Count == 0)
						{
							lines.Add("No content.");
						}

						string nextReadTip = string.Empty;
						if (endShown < totalLines)
							nextReadTip = $"{Environment.NewLine}(Continue reading from line {endShown + 1}, e.g. {endShown + 1}-{Math.Min(endShown + 100, totalLines)})";

						var output = $"""
							[FILE READING]
							File: {path}
							Showing: {startLine}-{endShown}
							Total lines: {totalLines}
							[CONTENT START]
							{string.Join(Environment.NewLine, lines)}
							[CONTENT END]{nextReadTip}
							""";
						sb.AppendLine(output);
					}
					if (directoryExists)
					{
						if (maxDepth < 1)
							maxDepth = 1;

						int totalCount = 0;
						var ignorePatterns = ignoreDirectories ?? [".git", Directories.WorkingHome];
						var ignore = GlobTextSet.ParseNames(ignorePatterns, GlobCase.PlatformDefault);

						void Traverse(string currentPath, int depth, string indent)
						{
							if (depth > maxDepth)
								return;

							var entries = Directory.GetFileSystemEntries(currentPath)
								.OrderBy(e => File.Exists(e) ? 0 : 1)
								.ThenBy(e => e);

							foreach (var entry in entries)
							{
								var name = Path.GetFileName(entry);

								if (Directory.Exists(entry))
								{
									string count = "?";
									try
									{
										count = Directory.GetFileSystemEntries(entry).Length.ToString();
									}
									catch { /* ignore */ }

									if (offset <= totalCount && totalCount <= offset + maxEntries)
									{
										try
										{
											var edited = Directory.GetLastWriteTime(entry).ToString("yyyy-MM-dd HH:mm");
											sb.AppendLine($"{indent}[DIR]  {name} ({count} items, {edited})");
										}
										catch
										{
											sb.AppendLine($"{indent}[DIR]  {name} ({count} items) [ERROR GETTING INFO]");
										}
									}

									totalCount++;

									if (ignore.Matches(name))
										sb.AppendLine($"{indent}  Directory ignored");
									else
										Traverse(entry, depth + 1, indent + "  ");
								}
								if (File.Exists(entry))
								{
									if (offset <= totalCount && totalCount <= offset + maxEntries)
									{
										try
										{
											var fileMetrics = FileUtils.GetFileMetrics(entry);
											var sizeStr = FileUtils.BytesToDisplaySize(fileMetrics.Size);
											var linesStr = fileMetrics.LineCount != null ? $"{fileMetrics.LineCount} lines" : "binary";
											var edited = fileMetrics.Modified.ToString("yyyy-MM-dd HH:mm");

											sb.AppendLine($"{indent}[FILE] {name} ({sizeStr}, {linesStr}, {edited})");
										}
										catch
										{
											sb.AppendLine($"{indent}[FILE] {name} [ERROR GETTING INFO]");
										}
									}

									totalCount++;
								}
							}
						}

						sb.AppendLine($"[DIRECTORY LISTING]");
						sb.AppendLine($"Path: {path}");
						sb.AppendLine($"Max depth: {maxDepth}");
						sb.AppendLine($"Offset: {offset}, Max entries: {maxEntries}");
						if (ignorePatterns.Length > 0)
							sb.AppendLine($"Ignored directories: {string.Join(", ", ignorePatterns)}");
						else
							sb.AppendLine("No ignored directories.");
						sb.AppendLine();

						Traverse(fullPath, 1, "");

						if (offset > totalCount)
						{
							sb.AppendLine($"Offset is too large. (offset:{offset} > total count:{totalCount})");
						}
						else if (offset + maxEntries < totalCount)
						{
							sb.AppendLine();
							sb.AppendLine($"... truncated ({totalCount - offset - maxEntries} entries more avalable)");
						}

						if (!fileExists)
						{
							ctx.Call.SetStatusIcon(MaterialIconKind.FolderEye);

							int startEntry = offset;
							int totalEntries = totalCount;
							int endEntry = Math.Min(offset + maxEntries, totalEntries);
							string boldDirName = string.IsNullOrWhiteSpace(path) ? "" : $"**{path.MarkupEscape()}**";
							ctx.Call.SetStatusTitle(endEntry == totalEntries ?
								(startEntry == 0 ? boldDirName : $"{boldDirName} *({startEntry}~{endEntry})*") :
								$"{boldDirName} *({startEntry}~{endEntry} / {totalEntries})*");
						}
					}
					if (!anyExists)
					{
						ctx.Call.SetStatus(MaterialIconKind.FileDocumentError, $"**{path.MarkupEscape()}**");
						ctx.Call.SetResult($"No such file or directory found: '{path}'.");
						return ToolExecutionResult.Failed;
					}

					ctx.Call.SetResult(sb.ToString());
					return ToolExecutionResult.Succeeded;
				}
				catch (Exception ex)
				{
					ctx.Call.SetResult($"Error reading file: {ex.Message}");
					return ToolExecutionResult.Failed;
				}
			});
		}
	}
}
