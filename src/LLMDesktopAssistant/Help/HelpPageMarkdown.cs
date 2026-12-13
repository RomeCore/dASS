using System.Text.RegularExpressions;

namespace LLMDesktopAssistant.Help
{
	/// <summary>
	/// Turns a help page document into the one-line summary the addon catalogue shows and ranks.
	/// </summary>
	/// <remarks>
	/// The summary is the first prose line of the document: headings, alerts, tables, lists and fenced code say
	/// nothing about what the page is for, while the opening sentence does. A page that declares its own
	/// 'description' in frontmatter keeps that instead.
	/// </remarks>
	internal static partial class HelpPageMarkdown
	{
		private const int MaxSummaryLength = 200;

		/// <summary>
		/// Gets the summary of the specified markdown document, or an empty string when the document has no prose.
		/// </summary>
		public static string GetSummary(string markdown)
		{
			if (string.IsNullOrWhiteSpace(markdown))
				return string.Empty;

			var inFence = false;
			foreach (var rawLine in markdown.Split('\n'))
			{
				var line = rawLine.Trim();

				if (line.StartsWith("```", StringComparison.Ordinal))
				{
					inFence = !inFence;
					continue;
				}

				if (inFence || line.Length == 0)
					continue;

				if (line[0] is '#' or '>' or '|' or '-' or '*' or '+' or '=')
					continue;

				if (TrySkipOrderedListItem(line))
					continue;

				return Truncate(Flatten(line));
			}

			return string.Empty;
		}

		private static bool TrySkipOrderedListItem(string line)
		{
			var index = 0;
			while (index < line.Length && char.IsAsciiDigit(line[index]))
				index++;

			return index > 0 && index < line.Length && line[index] is '.' or ')';
		}

		/// <summary>
		/// Drops the inline markup so the summary reads as a sentence in a one-line list.
		/// </summary>
		private static string Flatten(string line)
		{
			var text = LinkRegex().Replace(line, match => match.Groups[1].Value);
			text = EmphasisRegex().Replace(text, string.Empty);
			text = CodeSpanRegex().Replace(text, match => match.Groups[1].Value);

			return WhitespaceRegex().Replace(text, " ").Trim();
		}

		private static string Truncate(string text)
		{
			if (text.Length <= MaxSummaryLength)
				return text;

			var cut = text.LastIndexOf(' ', MaxSummaryLength);
			if (cut <= 0)
				cut = MaxSummaryLength;

			return text[..cut].TrimEnd() + "...";
		}

		[GeneratedRegex(@"\[([^\]]*)\]\([^)]*\)")]
		private static partial Regex LinkRegex();

		[GeneratedRegex(@"\*\*|__|\*|_")]
		private static partial Regex EmphasisRegex();

		[GeneratedRegex(@"`([^`]*)`")]
		private static partial Regex CodeSpanRegex();

		[GeneratedRegex(@"\s+")]
		private static partial Regex WhitespaceRegex();
	}
}
