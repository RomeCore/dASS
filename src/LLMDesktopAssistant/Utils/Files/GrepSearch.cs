using System.Text;
using System.Text.RegularExpressions;

namespace LLMDesktopAssistant.Utils.Files
{
	/// <summary>
	/// Searches file contents for a regular expression over the files a glob selects.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The engine is pure: it walks what it is given, resolves no path against a working directory and
	/// asks no access policy. The caller resolves the root, which is also why the working directory is
	/// a parameter - the relative paths in the result are the caller's vocabulary, not the engine's.
	/// </para>
	/// <para>
	/// A file is read whole, but only after the size check, so memory is bounded by
	/// <see cref="GrepOptions.MaxFileSizeBytes"/> instead of by the tree. Matching itself streams
	/// through the lines and stops growing once the per-file limit is reached.
	/// </para>
	/// </remarks>
	public static class GrepSearch
	{
		/// <summary>
		/// Searches one file, without walking anything.
		/// </summary>
		/// <param name="fullPath">The absolute path of the file.</param>
		/// <param name="workingDirectory">The directory the result's relative path is expressed against.</param>
		/// <param name="options">What to look for and how far to go.</param>
		/// <param name="onFileMatch">Called with the file once it produced a result.</param>
		/// <param name="cancellationToken">Checked per line.</param>
		/// <returns>The result; it holds at most one file.</returns>
		public static GrepResult SearchFile(string fullPath, string workingDirectory, GrepOptions options,
			Action<GrepFileMatch>? onFileMatch = null, CancellationToken cancellationToken = default)
		{
			var searcher = new Searcher(options, workingDirectory, onFileMatch, null);
			searcher.Process(fullPath, cancellationToken);
			return searcher.ToResult();
		}

		/// <summary>
		/// Walks the search and searches every selected file.
		/// </summary>
		/// <param name="search">The resolved walk, whose pattern already selects the include set.</param>
		/// <param name="options">What to look for and how far to go.</param>
		/// <param name="workingDirectory">The directory the result's relative paths are expressed against.</param>
		/// <param name="onFileMatch">Called with each file as soon as it produced a result.</param>
		/// <param name="onProgress">Called after every file, including the skipped ones.</param>
		/// <param name="cancellationToken">Checked once per entry and once per line.</param>
		/// <returns>The result, with the counters the limits produced.</returns>
		public static GrepResult Search(GlobSearch search, GrepOptions options, string workingDirectory,
			Action<GrepFileMatch>? onFileMatch = null,
			Action<GrepProgress>? onProgress = null,
			CancellationToken cancellationToken = default)
		{
			var searcher = new Searcher(options, workingDirectory, onFileMatch, onProgress);

			var walkOptions = new GlobWalkOptions
			{
				Files = true,
				Directories = false,
				Limit = 0,
				Ignore = options.Ignore,
			};

			using var entries = GlobWalker.Enumerate(search, walkOptions, cancellationToken).GetEnumerator();

			while (entries.MoveNext())
			{
				cancellationToken.ThrowIfCancellationRequested();

				var entry = entries.Current;

				if (searcher.IsExcluded(entry.FullPath, search.StartingPath))
					continue;

				searcher.Process(entry.FullPath, cancellationToken);

				if (!searcher.FileLimitReached)
					continue;

				// One more step tells a walk that ended exactly at the limit from a cut one.
				if (entries.MoveNext())
					searcher.Truncated = true;

				break;
			}

			return searcher.ToResult();
		}

		private sealed class Searcher(
			GrepOptions options,
			string workingDirectory,
			Action<GrepFileMatch>? onFileMatch,
			Action<GrepProgress>? onProgress)
		{
			private readonly Regex _regex = CreateRegex(options);
			private readonly List<GrepFileMatch> _files = [];

			private int _scanned;
			private int _matched;
			private int _matches;
			private int _contextLines;
			private int _skippedBinary;
			private int _skippedLarge;
			private int _unreadable;

			public bool Truncated { get; set; }

			public bool FileLimitReached => options.LimitFiles > 0 && _matched >= options.LimitFiles;

			/// <summary>
			/// True when an exclude pattern drops the file. The patterns are written relative to the
			/// starting path, which is the directory the caller named, not the walk root the include
			/// prefix moved to.
			/// </summary>
			public bool IsExcluded(string fullPath, string startingPath)
			{
				if (options.Exclude.Count == 0)
					return false;

				var relative = Path.GetRelativePath(startingPath, fullPath);

				foreach (var exclude in options.Exclude)
				{
					if (GlobPathMatcher.Matches(exclude, relative, startingPath))
						return true;
				}

				return false;
			}

			public void Process(string fullPath, CancellationToken cancellationToken)
			{
				_scanned++;

				try
				{
					// One open per file: the size, the binary probe and the lines all come from the
					// same stream, because the probe used to mean a second open for every file in the tree.
					using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read,
						FileShare.Read, 4096, FileOptions.SequentialScan);

					if (stream.Length == 0)
						return;

					if (options.MaxFileSizeBytes > 0 && stream.Length > options.MaxFileSizeBytes)
					{
						_skippedLarge++;
						return;
					}

					if (FileUtils.IsBinary(stream))
					{
						_skippedBinary++;
						return;
					}

					stream.Position = 0;

					var fileMatch = Match(fullPath, ReadLines(stream), cancellationToken);

					if (fileMatch is null)
						return;

					_files.Add(fileMatch);
					_matched++;
					_matches += fileMatch.MatchCount;
					_contextLines += fileMatch.ContextCount;
					Truncated |= fileMatch.Truncated;
					onFileMatch?.Invoke(fileMatch);
				}
				catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
				{
					_unreadable++;
				}
				finally
				{
					onProgress?.Invoke(new GrepProgress(_scanned, _matched, _matches));
				}
			}

			private static List<string> ReadLines(Stream stream)
			{
				using var reader = new StreamReader(stream, Encoding.UTF8,
					detectEncodingFromByteOrderMarks: true);

				var lines = new List<string>();

				while (reader.ReadLine() is { } line)
					lines.Add(line);

				return lines;
			}

			public GrepResult ToResult() => new()
			{
				Files = _files,
				ScannedFiles = _scanned,
				MatchCount = _matches,
				ContextLineCount = _contextLines,
				SkippedBinaryFiles = _skippedBinary,
				SkippedLargeFiles = _skippedLarge,
				UnreadableFiles = _unreadable,
				Truncated = Truncated,
			};

			/// <summary>
			/// Finds the matching lines and renders them together with their context. The whole file is
			/// scanned even after the line limit is reached, because "the result is cut" has to be the
			/// truth and not a guess about the lines that were never looked at.
			/// </summary>
			private GrepFileMatch? Match(string fullPath, List<string> lines, CancellationToken cancellationToken)
			{
				var matchedLines = new SortedSet<int>();

				// The first match of a line is all an ordinary search renders; the full occurrence list
				// exists only for the mode that asked for it, so the common path allocates none.
				var firstByLine = new Dictionary<int, Match>();
				var allByLine = options.OnlyMatching ? new Dictionary<int, List<Match>>() : null;

				var matchCount = 0;
				var matchingLineCount = 0;

				for (var i = 0; i < lines.Count; i++)
				{
					cancellationToken.ThrowIfCancellationRequested();

					// Match walks the first hit and only pays for the rest when the line actually matched,
					// instead of building a collection for every line in the file.
					var first = _regex.Match(lines[i]);

					if (!first.Success)
						continue;

					var count = 1;
					List<Match>? occurrences = options.OnlyMatching ? [first] : null;

					for (var next = first.NextMatch(); next.Success; next = next.NextMatch())
					{
						count++;
						occurrences?.Add(next);
					}

					matchCount += count;
					matchingLineCount++;

					if (options.LimitLinesPerFile > 0 && matchedLines.Count >= options.LimitLinesPerFile)
						continue;

					matchedLines.Add(i);
					firstByLine[i] = first;

					if (occurrences is not null)
						allByLine![i] = occurrences;
				}

				if (matchedLines.Count == 0)
					return null;

				var selected = new SortedSet<int>();

				foreach (var index in matchedLines)
				{
					var start = Math.Max(0, index - options.BeforeContext);
					var end = Math.Min(lines.Count - 1, index + options.AfterContext);

					for (var line = start; line <= end; line++)
						selected.Add(line);
				}

				var output = new List<GrepLine>(selected.Count);
				var contextCount = 0;

				foreach (var index in selected)
				{
					if (!firstByLine.TryGetValue(index, out var firstMatch))
					{
						output.Add(CreateLine(index, lines[index], isContext: true, null));
						contextCount++;
						continue;
					}

					if (allByLine is not null && allByLine.TryGetValue(index, out var all))
					{
						foreach (var match in all)
							output.Add(CreateLine(index, lines[index], isContext: false, match));
					}
					else
					{
						output.Add(CreateLine(index, lines[index], isContext: false, firstMatch));
					}
				}

				return new GrepFileMatch
				{
					FullPath = fullPath,
					RelativePath = Path.GetRelativePath(workingDirectory, fullPath),
					Lines = output,
					MatchCount = matchCount,
					ContextCount = contextCount,
					Truncated = options.LimitLinesPerFile > 0 && matchingLineCount > options.LimitLinesPerFile,
				};
			}

			private GrepLine CreateLine(int index, string text, bool isContext, Match? match)
			{
				var truncated = false;

				if (options.MaxLineLength > 0 && text.Length > options.MaxLineLength)
				{
					text = text[..options.MaxLineLength];
					truncated = true;
				}

				return new GrepLine
				{
					Number = index + 1,
					Text = text,
					IsContext = isContext,
					Column = match is null ? null : match.Index + 1,
					Match = match?.Value,
					IsTruncated = truncated,
				};
			}
		}

		/// <summary>
		/// Compiles the pattern once per search. The timeout keeps a catastrophic model-written regex
		/// from pinning the thread: it surfaces as a match timeout instead of a hang.
		/// </summary>
		private static Regex CreateRegex(GrepOptions options)
		{
			var pattern = options.FixedStrings ? Regex.Escape(options.Pattern) : options.Pattern;

			if (options.WholeWord)
				pattern = $@"\b(?:{pattern})\b";

			var regexOptions = RegexOptions.Compiled;

			if (options.IgnoreCase)
				regexOptions |= RegexOptions.IgnoreCase;

			return new Regex(pattern, regexOptions, TimeSpan.FromSeconds(5));
		}
	}
}
