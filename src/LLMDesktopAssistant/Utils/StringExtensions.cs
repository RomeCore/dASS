using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using LLMDesktopAssistant.Controls.Text;
using LLMDesktopAssistant.Markdown;
using RCLargeLanguageModels;

namespace LLMDesktopAssistant.Utils
{
	public static class StringExtensions
	{
		public static string? ToNullIfEmpty(this string? value)
		{
			if (string.IsNullOrEmpty(value))
				return null;
			return value;
		}

		public static string? ToNullIfWhiteSpace(this string? value)
		{
			if (string.IsNullOrWhiteSpace(value))
				return null;
			return value;
		}

		public static string Slugify(this string phrase)
		{
			if (string.IsNullOrWhiteSpace(phrase))
			{
				return string.Empty;
			}

			// 1. Lowercase the string
			string str = phrase.ToLowerInvariant();

			// 2. Remove diacritics (accents) like á, é, ö into a, e, o
			string normalizedString = str.Normalize(NormalizationForm.FormD);
			StringBuilder stringBuilder = new StringBuilder();

			foreach (char c in normalizedString)
			{
				UnicodeCategory unicodeCategory = CharUnicodeInfo.GetUnicodeCategory(c);
				if (unicodeCategory != UnicodeCategory.NonSpacingMark)
				{
					stringBuilder.Append(c);
				}
			}

			str = stringBuilder.ToString().Normalize(NormalizationForm.FormC);

			// 3. Invalid characters removal
			str = Regex.Replace(str, @"[^a-z0-9\s-]", "");

			// 4. Convert multiple spaces into a single space
			str = Regex.Replace(str, @"\s+", " ").Trim();

			// 5. Replace spaces with hyphens
			str = Regex.Replace(str, @"\s", "-");

			return str;
		}

		/// <summary>
		/// Prefixes every line of the specified text with the indent string, so a multiline fragment stays
		/// inside the markdown list item it is nested under.
		/// </summary>
		/// <param name="str">The text to indent.</param>
		/// <param name="indentString">The prefix appended to every indented line.</param>
		/// <param name="addIndentToFirstLine">Whether the first line is indented too. Pass <see langword="false"/>
		/// when the first line already sits after the list bullet.</param>
		/// <returns>The indented text, or the original text when it is null or empty.</returns>
		public static string Indent(this string str, string indentString = "\t", bool addIndentToFirstLine = true)
		{
			if (string.IsNullOrEmpty(str))
			{
				return str;
			}

			string[] array = str.SplitLines();
			StringBuilder stringBuilder = new StringBuilder();
			for (int i = 0; i < array.Length; i++)
			{
				if (i > 0 || addIndentToFirstLine)
				{
					stringBuilder.Append(indentString);
				}

				stringBuilder.Append(array[i]);
				if (i < array.Length - 1)
				{
					stringBuilder.AppendLine();
				}
			}

			return stringBuilder.ToString();
		}

		public static string MarkdownEscape(this string text)
		{
			return MarkdownEscaper.Escape(text) ?? string.Empty;
		}

		public static string MarkupEscape(this string text)
		{
			return InlineMarkup.Escape(text) ?? string.Empty;
		}

		public static string? TruncateEnd(this string? text, int maxLength, string suffix = "...")
		{
			if (string.IsNullOrEmpty(text))
				return text;
			if (text.Length <= maxLength)
				return text;
			return string.Concat(text.AsSpan(0, maxLength - suffix.Length), suffix);
		}
	}
}