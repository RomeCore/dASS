using System.Text;
using System.Text.Json.Nodes;
using RCLargeLanguageModels;

namespace LLMDesktopAssistant.Addons.Search
{
	/// <summary>
	/// The formatting helpers for the <see cref="IAddonAgenticSearchProvider"/> implementations:
	/// they keep the rendered prompt fragments compact and consistent across the addon kinds.
	/// </summary>
	public static class AddonSearchFormatting
	{
		/// <summary>
		/// The maximum length of an inline text fragment (a description, a manual, etc.).
		/// </summary>
		public const int MaxInlineLength = 400;

		private static readonly char[] WhitespaceSeparators = [' ', '\t', '\r', '\n'];

		/// <summary>
		/// Collapses the whitespace of the specified text and truncates it, so it always fits into a single
		/// markdown line.
		/// <para/>
		/// If level is <see cref="AddonSearchDetailLevel.Precise"/>, every line of the text is indented with two
		/// spaces instead of collapsing.
		/// </summary>
		public static string Inline(string? text, int maxLength = MaxInlineLength,
			AddonSearchDetailLevel level = AddonSearchDetailLevel.Default)
		{
			if (string.IsNullOrWhiteSpace(text))
				return string.Empty;

			if (level is AddonSearchDetailLevel.Precise)
				return text.Indent("  ", addIndentToFirstLine: false);

			var collapsed = string.Join(" ", text.Split(WhitespaceSeparators, StringSplitOptions.RemoveEmptyEntries));
			if (collapsed.Length <= maxLength)
				return collapsed;

			return collapsed[..maxLength].TrimEnd() + "…";
		}

		/// <summary>
		/// Appends a markdown list item for the specified addon: '- `name` (suffix)  - description'.
		/// </summary>
		public static void AppendItem(StringBuilder builder, AddonSearchDetailLevel level,
			string name, string? description, string? nameSuffix = null)
		{
			builder.Append("- `").Append(name).Append('`');

			if (!string.IsNullOrEmpty(nameSuffix))
				builder.Append(' ').Append(nameSuffix);

			if (!string.IsNullOrEmpty(description))
			{
				var inlineDescription = Inline(description, level: level);
				if (inlineDescription.Length > 0)
					builder.Append("  - ").Append(inlineDescription);
			}

			builder.AppendLine();
		}

		/// <summary>
		/// Appends the diagnostic an addon carries: all of its codes, messages and exceptions, fatal or not.
		/// Does nothing when the addon has no diagnostic.
		/// </summary>
		public static void AppendDiagnostic(StringBuilder builder, AddonDiagnostic? diagnostic)
		{
			if (diagnostic is null)
				return;

			var codes = Enum.GetValues<AddonDiagnosticCode>()
				.Where(flag => flag is not AddonDiagnosticCode.None && diagnostic.Codes.HasFlag(flag))
				.ToList();
			if (codes.Count > 0)
				builder.Append("  - diagnostic codes: ").AppendLine(string.Join(", ", codes));

			foreach (var message in diagnostic.Messages)
				if (!string.IsNullOrWhiteSpace(message))
					builder.Append("  - diagnostic message: ").AppendLine(message);

			foreach (var exception in diagnostic.Exceptions)
				builder.Append("  - diagnostic exception: ")
					.Append(exception.GetType().Name).Append(": ").AppendLine(exception.Message);
		}

		/// <summary>
		/// Appends the common addon metadata block (tags, source pack and home directory) used by the
		/// providers in the detailed mode.
		/// </summary>
		public static void AppendMetadata(StringBuilder builder,
			IEnumerable<string> tags, string? sourcePackName, string? path)
		{
			var tagList = tags.ToList();
			if (tagList.Count > 0)
				builder.Append("  - tags: ").AppendLine(string.Join(", ", tagList));

			if (!string.IsNullOrEmpty(sourcePackName))
				builder.Append("  - pack: ").AppendLine(sourcePackName);

			if (!string.IsNullOrEmpty(path))
				builder.Append("  - path: ").AppendLine(path);
		}
	}
}
