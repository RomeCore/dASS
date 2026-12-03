using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.MVVM.Additional.Script;
using LLMDesktopAssistant.LLM.MVVM.Additional.Tool;
using LLMDesktopAssistant.Tools.Execution.Domain;

namespace LLMDesktopAssistant.Tools.Execution.Support
{
	/// <summary>
	/// Creates and updates the script view a script tool attaches to its call.
	/// </summary>
	public static class ScriptPreview
	{
		private const string replacementKey = "script-preview";

		/// <summary>
		/// Publishes the first lines of the script to the call's header strip, or does nothing in a
		/// non-UI or script-world invocation.
		/// </summary>
		/// <returns><see langword="true"/> when the text exceeded the card limits.</returns>
		public static bool Update(IToolExecutionContext context, string? text, string? language,
			string? prompt, bool streaming)
		{
			if (context.Call is not ToolCall call || !context.RunningInUi)
				return false;

			// An empty argument would only add an invisible item to the card body.
			if (string.IsNullOrWhiteSpace(text))
				return false;

			var envelope = call.AdditionalData.GetAll<AdditionalChatDataToolHeaderItem>()
				.FirstOrDefault(item => item.Content is ScriptPreviewAdditionalData);

			if (envelope?.Content is not ScriptPreviewAdditionalData part)
			{
				part = new ScriptPreviewAdditionalData
				{
					IsTemporary = true,
					ReplacementKey = replacementKey
				};

				envelope = new AdditionalChatDataToolHeaderItem
				{
					Content = part,
					IsTemporary = true
				};

				call.AddAttachment(envelope);
			}

			part.Apply(text, language, prompt, streaming);
			return part.IsTruncated;
		}

		/// <summary>
		/// Whether the argument is a single path token with one of the given extensions.
		/// </summary>
		/// <param name="text">The raw argument.</param>
		/// <param name="extensions">The extensions that mark a script file for this tool.</param>
		public static bool IsPath(string? text, params string[] extensions)
		{
			if (string.IsNullOrWhiteSpace(text))
				return false;

			foreach (var c in text)
				if (char.IsWhiteSpace(c) || c is '"' or '\'')
					return false;

			foreach (var extension in extensions)
				if (text.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
					return true;

			return false;
		}

		/// <summary>
		/// The highlighting language, or <see langword="null"/> when the argument is a path.
		/// </summary>
		/// <param name="text">The raw argument.</param>
		/// <param name="language">The tool's language.</param>
		/// <param name="extensions">The extensions that mark a script file for this tool.</param>
		public static string? LanguageFor(string? text, string language, params string[] extensions)
			=> IsPath(text, extensions) ? null : language;

		/// <summary>
		/// The shell prompt for a single-line shell script, or <see langword="null"/>.
		/// </summary>
		/// <param name="text">The raw argument.</param>
		/// <param name="extensions">The extensions that mark a script file for this tool.</param>
		public static string? PromptFor(string? text, params string[] extensions)
		{
			if (string.IsNullOrWhiteSpace(text) || IsPath(text, extensions))
				return null;

			return text.Contains('\n') || text.Contains('\r') ? null : "$ ";
		}
	}
}
