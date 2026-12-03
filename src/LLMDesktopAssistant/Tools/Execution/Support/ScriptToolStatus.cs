using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Tools.Execution.Support
{
	/// <summary>
	/// The status line of a script tool: the model's title plus the script line count.
	/// </summary>
	public static class ScriptToolStatus
	{
		/// <summary>
		/// Builds the status title for the current arguments.
		/// </summary>
		/// <param name="callTitle">The model-written title, or <see langword="null"/>.</param>
		/// <param name="text">The raw script argument.</param>
		/// <param name="streaming">Whether the argument is still arriving.</param>
		public static string Compose(string? callTitle, string? text, bool streaming)
		{
			var lines = CountLines(text);

			if (!string.IsNullOrWhiteSpace(callTitle))
				return streaming
					? Locale.Format("tool.status.script.captioned", callTitle.MarkupEscape(), lines)
					: callTitle.MarkupEscape();

			return streaming
				? Locale.Format("tool.status.script.lines", lines)
				: Locale.Get("tool.status.script.running");
		}

		/// <summary>
		/// Counts the lines of the raw argument.
		/// </summary>
		public static int CountLines(string? text)
		{
			if (string.IsNullOrWhiteSpace(text))
				return 0;

			var count = 1;
			foreach (var c in text.TrimEnd('\r', '\n'))
				if (c == '\n')
					count++;

			return count;
		}
	}
}
