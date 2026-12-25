using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Addons.Use
{
	/// <summary>
	/// Formats the addon content returned by <c>addon-use</c>.
	/// </summary>
	public static class AddonUseContent
	{
		/// <summary>
		/// Builds the addon body with the home path note appended.
		/// </summary>
		public static string Build(string? body, string label, string? homeDirectory)
		{
			body ??= string.Empty;
			if (string.IsNullOrWhiteSpace(homeDirectory))
				return body;

			return $"""
				{body}

				---

				**Note**: all paths in the {label} are relative to its home path: *{homeDirectory.MarkdownEscape()}*
				""";
		}
	}
}
