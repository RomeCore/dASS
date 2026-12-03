using LiteDB;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.LLM.MVVM.Additional.Script
{
	/// <summary>
	/// The script view a script tool attaches to its call: the first lines of the script, highlighted.
	/// </summary>
	/// <remarks>
	/// Temporary by default, because the script itself already lives in the call arguments; the data is
	/// still plain BSON-friendly values, so persisting it later needs no shape change.
	/// </remarks>
	[ViewModelFor(typeof(ScriptPreviewView))]
	public sealed class ScriptPreviewAdditionalData : AdditionalChatData
	{
		/// <summary>
		/// The maximum number of script lines shown in the card.
		/// </summary>
		public const int MaxLines = 20;

		/// <summary>
		/// The maximum number of characters shown in the card.
		/// </summary>
		public const int MaxChars = 2000;

		/// <inheritdoc/>
		[BsonIgnore]
		public override int Order => -100;

		/// <summary>
		/// The displayed script text: the beginning of the argument, already truncated.
		/// </summary>
		public string? Code
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The syntax-highlighting language, or <see langword="null"/> for plain text (a file path).
		/// </summary>
		public string? Language
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The shell prompt shown before a single-line shell script, or <see langword="null"/>.
		/// </summary>
		public string? Prompt
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// Whether the text was cut before its end.
		/// </summary>
		public bool IsTruncated
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The number of lines left out, or 0 when the end was cut mid-line or not at all.
		/// </summary>
		public int HiddenLines
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The localized truncation footer, or <see langword="null"/> when nothing was cut.
		/// </summary>
		public string? FooterText
		{
			get;
			private set => SetProperty(ref field, value);
		}

		/// <summary>
		/// Whether the prompt is shown.
		/// </summary>
		[BsonIgnore]
		public bool HasPrompt => !string.IsNullOrEmpty(Prompt);

		/// <summary>
		/// Whether the truncation footer is shown.
		/// </summary>
		[BsonIgnore]
		public bool HasFooter => !string.IsNullOrEmpty(FooterText);

		/// <summary>
		/// Replaces the displayed text from the raw argument, applying the card limits.
		/// </summary>
		/// <param name="text">The raw argument.</param>
		/// <param name="language">The highlighting language, or <see langword="null"/>.</param>
		/// <param name="prompt">The shell prompt, or <see langword="null"/>.</param>
		/// <param name="streaming">Whether the text is still arriving, so the hidden count is unknown.</param>
		public void Apply(string? text, string? language, string? prompt, bool streaming)
		{
			var normalized = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd();
			var allLines = normalized.Length == 0 ? [] : normalized.Split('\n');

			var lineLimited = allLines.Length > MaxLines;
			var shownLines = lineLimited ? allLines[..MaxLines] : allLines;
			var shown = string.Join('\n', shownLines);

			var charLimited = shown.Length > MaxChars;
			if (charLimited)
			{
				shown = shown[..MaxChars];
				lineLimited = false;
			}

			Code = shown;
			Language = language;
			Prompt = prompt;
			HiddenLines = lineLimited && !streaming ? allLines.Length - MaxLines : 0;
			IsTruncated = lineLimited || charLimited;
			IsVisible = shown.Length > 0;

			FooterText = HiddenLines > 0
				? Locale.Format("tool.script.preview.more", HiddenLines)
				: IsTruncated ? Locale.Get("tool.script.preview.truncated") : null;

			RaisePropertyChanged(nameof(HasPrompt));
			RaisePropertyChanged(nameof(HasFooter));
		}
	}
}
