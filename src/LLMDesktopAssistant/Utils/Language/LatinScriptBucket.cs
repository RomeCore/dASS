namespace LLMDesktopAssistant.Utils.Language
{
	/// <summary>
	/// How well the Latin script of a text is covered by tokenizer vocabularies, which sets its price per letter.
	/// </summary>
	public enum LatinScriptBucket
	{
		/// <summary>
		/// English and anything that is not natural-language prose - identifiers, paths and numbers.
		/// </summary>
		Fast,

		/// <summary>
		/// Western European languages: German, Spanish, French, Portuguese, Indonesian, Dutch and Swedish.
		/// </summary>
		Mid,

		/// <summary>
		/// Morphologically rich languages whose inflection defeats an English-trained vocabulary: Czech,
		/// Finnish, Hungarian, Polish, Romanian, Turkish and Vietnamese.
		/// </summary>
		Slow
	}
}
