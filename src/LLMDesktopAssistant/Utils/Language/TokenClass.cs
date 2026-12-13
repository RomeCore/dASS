namespace LLMDesktopAssistant.Utils.Language
{
	/// <summary>
	/// One priced unit <see cref="HeuristicTokenizer"/> counts a text in.
	/// </summary>
	/// <remarks>
	/// Members before <see cref="Digit"/> cost one unit per character; <see cref="Digit"/> costs one unit
	/// per group of three, and <see cref="Indent"/> one unit per run of separators.
	/// </remarks>
	public enum TokenClass : byte
	{
		/// <summary>
		/// A space, tab or Unicode separator. Never priced - a single space belongs to the word after it.
		/// </summary>
		Space,

		/// <summary>
		/// A Latin-script letter, priced by the language bucket instead of by one coefficient.
		/// </summary>
		Latin,

		/// <summary>
		/// A Cyrillic letter.
		/// </summary>
		Cyrillic,

		/// <summary>
		/// A Greek letter.
		/// </summary>
		Greek,

		/// <summary>
		/// A Han, kana or hangul character.
		/// </summary>
		Cjk,

		/// <summary>
		/// An Arabic, Hebrew or other Semitic-script letter.
		/// </summary>
		Semitic,

		/// <summary>
		/// A Devanagari, Bengali, Tamil, Thai, Lao, Myanmar or Khmer letter.
		/// </summary>
		Indic,

		/// <summary>
		/// A punctuation mark or symbol.
		/// </summary>
		Punct,

		/// <summary>
		/// A group of up to three decimal digits, which is how delimiters group numbers.
		/// </summary>
		Digit,

		/// <summary>
		/// A single line break character.
		/// </summary>
		Newline,

		/// <summary>
		/// A run of two or more spaces, tabs or non-breaking spaces - indentation or alignment.
		/// </summary>
		/// <remarks>
		/// A run a tokenizer vocabulary merges costs one unit; a run long enough to outgrow the merge costs a
		/// unit per additional 128 spaces, which is what stops a page of padding from reading as one token.
		/// </remarks>
		Indent,

		/// <summary>
		/// A single emoji code point, modifiers attached to the previous emoji excluded.
		/// </summary>
		Emoji
	}
}
