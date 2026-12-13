using System.Globalization;
using System.Text;
using RCParsing;

namespace LLMDesktopAssistant.Utils.Language
{
	/// <summary>
	/// Estimates a model token count from character classes alone - no vocabulary, no network, no weights.
	/// </summary>
	/// <remarks>
	/// Every character is classified into one <see cref="TokenClass"/>, every class is priced by a coefficient
	/// measured on a 24-tokenizer x 56-text matrix, and the sum is the estimate. Against the median of 16 modern
	/// tokenizers it scores 6.9% mean absolute percentage error, where <c>length / 4</c> scores 24.2%.
	/// <para>
	/// It targets the median model, so it is off by twice its average error for any single one - present the
	/// result as an estimate, never as a measured <c>usage</c> figure.
	/// </para>
	/// <para>
	/// Latin script is the only non-linear part: its cost per letter tracks vocabulary coverage rather than word
	/// length, so English, western European and morphologically rich languages carry three different prices and
	/// a stopword vote picks one. That vote is the only part of the estimate that looks past a single character.
	/// </para>
	/// </remarks>
	public static class HeuristicTokenizer
	{
		/// <summary>
		/// How many leading characters the stopword vote reads.
		/// </summary>
		/// <remarks>
		/// A language vote needs a few sentences of evidence, not a whole document; without the cap the vote
		/// becomes the most expensive part of a large estimate. Measured on the calibration corpus, the cap
		/// changes no result.
		/// </remarks>
		private const int VoteSampleLength = 8 * 1024;

		/// <summary>
		/// The scale every price is stored in, so a sum of prices is exact integer arithmetic.
		/// </summary>
		/// <remarks>
		/// The coefficients carry four decimals. Accumulated as doubles, the rounded result would depend on the
		/// order the classes happen to be added in, which makes a one-token difference unreproducible.
		/// </remarks>
		private const long PriceScale = 10_000;

		/// <summary>
		/// How many stopword hits a language needs before its bucket is trusted.
		/// </summary>
		private const int MinVoteHits = 2;

		/// <summary>
		/// The share of words a language needs to hit before its bucket is trusted, in percent.
		/// </summary>
		/// <remarks>
		/// Function words are 15-25% of real prose. Markup produces runs of incidental matches instead - the
		/// Portuguese <c>com</c> appears eight times in XML namespaces at a 1.9% share - so a hit count alone
		/// would read a config file as prose and overestimate it by a third.
		/// </remarks>
		private const int MinVoteSharePercent = 4;

		/// <summary>
		/// The number of <see cref="TokenClass"/> members, for the per-class counters.
		/// </summary>
		private const int TokenClassCount = (int)TokenClass.Emoji + 1;

		/// <summary>
		/// Where ASCII ends - below it a character's class is one table lookup, above it a code point has to be
		/// decoded and classified by ranges and Unicode category.
		/// </summary>
		private const int AsciiLimit = 128;

		/// <summary>
		/// The length of a separator run, in spaces, that a tokenizer vocabulary merges into a single token.
		/// </summary>
		/// <remarks>
		/// Measured on the median of 20 modern tokenizers: a run of up to 64 spaces costs one token however
		/// long it is. Indentation, alignment padding and markdown table cells live inside this length, which
		/// is why one flat price per run fits real text.
		/// </remarks>
		private const int FreeSeparatorRun = 64;

		/// <summary>
		/// The length of a separator run, in spaces, that costs one token beyond <see cref="FreeSeparatorRun"/>.
		/// </summary>
		/// <remarks>
		/// Measured, same corpus of 20 tokenizers: 128 spaces cost 2 tokens, 256 cost 3, 1024 cost 9 and 4096
		/// cost 33, so the tail is one token per 128 spaces. Without it a run of a thousand spaces was
		/// estimated at one token instead of nine.
		/// </remarks>
		private const int SeparatorsPerIndentUnit = 128;

		/// <summary>
		/// How many spaces a tab weighs when measuring a separator run.
		/// </summary>
		/// <remarks>
		/// Measured: 16 tabs cost one token and 1024 cost 64, where 128 spaces cost one token and 1024 cost 9 -
		/// a tab costs eight times as much per character at the top of the range.
		/// </remarks>
		private const int TabWidth = 8;

		/// <summary>
		/// The variation selector that gives the character before it an emoji presentation.
		/// </summary>
		private const int VariationSelector16 = 0xFE0F;

		/// <summary>
		/// The combining keycap that turns the digit before it into an emoji.
		/// </summary>
		private const int CombiningEnclosingKeycap = 0x20E3;

		/// <summary>
		/// Tokens per unit, scaled by <see cref="PriceScale"/>.
		/// </summary>
		/// <remarks>
		/// Measured, not invented: every real token of the calibration matrix was attributed to a character class
		/// and the prices were fitted, then refitted on the first half of every sample and scored on the second.
		/// <see cref="TokenClass.Latin"/> holds no price because its price depends on the language bucket, and
		/// <see cref="TokenClass.Digit"/> reads high on purpose - it absorbs the general cost of structured text,
		/// which regression could not separate from the digits themselves. Do not round these numbers into
		/// something that looks physical: the shipped set scores 6.9% where tidier ones scored 12%.
		/// </remarks>
		private static readonly long[] ClassPrices =
		[
			0,      // Space
			0,      // Latin
			3_583,  // Cyrillic - 2.8 characters per token
			5_543,  // Greek - 1.8
			7_502,  // Cjk - Han, kana and hangul, 1.33 characters per token
			5_604,  // Semitic - Arabic and Hebrew, 1.8
			6_665,  // Indic - 1.5
			5_355,  // Punct - 1.9 characters per token, but punctuation tokens are short and very common
			19_913, // Digit - per group of three
			3_778,  // Newline - per character, several line breaks often merge into one token
			8_848,  // Indent - per run of two or more separators
			15_185  // Emoji - per code point, a joined emoji family costs several of these
		];

		/// <summary>
		/// Which price applies to a letter of each Latin-script language, and the words that identify it.
		/// </summary>
		/// <remarks>
		/// Ordered by language code, because the stopword vote breaks a tie between equally frequent languages
		/// by that order. A single shared word - English <c>to</c> against Czech <c>je</c> - otherwise decides
		/// the bucket, which cost a factor of 2.6 on a Czech pangram when the order was dictionary order.
		/// </remarks>
		private static readonly (string Language, LatinScriptBucket Bucket, string[] Words)[] Languages =
		[
			("cs", LatinScriptBucket.Slow,
				["se", "na", "je", "že", "jako", "pro", "které", "byl", "jsou", "není", "ale", "také", "to",
				"při", "mezi", "velmi"]),
			("de", LatinScriptBucket.Mid,
				["der", "die", "und", "den", "von", "zu", "mit", "sich", "des", "auf", "ist", "nicht", "eine",
				"einem", "durch", "werden", "auch"]),
			("en", LatinScriptBucket.Fast,
				["the", "of", "and", "is", "that", "for", "with", "this", "from", "was", "were", "are", "be",
				"it", "not", "which", "by"]),
			("es", LatinScriptBucket.Mid,
				["el", "los", "una", "que", "por", "con", "para", "como", "sus", "del", "las", "pero", "más",
				"este", "entre", "muy"]),
			("fi", LatinScriptBucket.Slow,
				["ja", "on", "ei", "se", "että", "oli", "kun", "mutta", "myös", "voi", "joka", "tämä", "sekä"]),
			("fr", LatinScriptBucket.Mid,
				["le", "les", "des", "une", "que", "pour", "dans", "est", "sur", "avec", "pas", "plus", "sont",
				"cette", "mais", "aux"]),
			("hu", LatinScriptBucket.Slow,
				["és", "nem", "egy", "hogy", "van", "az", "is", "meg", "csak", "mert", "minden", "vagy", "már",
				"kell"]),
			("id", LatinScriptBucket.Mid,
				["yang", "dan", "untuk", "dengan", "tidak", "dari", "pada", "ini", "itu", "dalam", "juga",
				"akan", "adalah", "bisa"]),
			("nl", LatinScriptBucket.Mid,
				["het", "een", "van", "dat", "die", "met", "voor", "zijn", "niet", "aan", "ook", "maar",
				"wordt", "deze", "door"]),
			("pl", LatinScriptBucket.Slow,
				["nie", "się", "jest", "że", "oraz", "dla", "tego", "jak", "ale", "przez", "być", "może",
				"także", "bardzo"]),
			("pt", LatinScriptBucket.Mid,
				["os", "uma", "que", "por", "com", "para", "como", "dos", "das", "não", "mais", "pelo", "sua",
				"também", "muito"]),
			("ro", LatinScriptBucket.Slow,
				["și", "sau", "sunt", "care", "pentru", "din", "este", "fost", "mai", "prin", "dar", "acest",
				"foarte"]),
			("sv", LatinScriptBucket.Mid,
				["och", "att", "för", "som", "med", "den", "har", "inte", "det", "är", "till", "från", "också",
				"kan"]),
			("tr", LatinScriptBucket.Slow,
				["ve", "bir", "bu", "için", "ile", "olarak", "daha", "gibi", "çok", "ancak", "değil", "olan",
				"kadar"]),
			("vi", LatinScriptBucket.Slow,
				["và", "của", "không", "các", "trong", "được", "người", "những", "với", "một", "đã", "cho",
				"này", "như"])
		];

		/// <summary>
		/// The characters that fall back to a language when its stopwords are too rare to vote.
		/// </summary>
		/// <remarks>
		/// Ordered by preference: the bucket of the first language owning any character wins. Each set holds
		/// characters no other Latin-script language uses in bulk, which is what makes one of them decisive
		/// where a stopword count is not.
		/// </remarks>
		private static readonly (string Language, LatinScriptBucket Bucket, string Characters)[] DiacriticLanguages =
		[
			("cs", LatinScriptBucket.Slow, "\u011B\u0161\u010D\u0159\u017E\u016F"),
			("pl", LatinScriptBucket.Slow, "\u0105\u0107\u0119\u0142\u0144\u015B\u017A\u017C"),
			("hu", LatinScriptBucket.Slow, "\u0151\u0171"),
			("ro", LatinScriptBucket.Slow, "\u0219\u021B"),
			("tr", LatinScriptBucket.Slow, "\u0131\u011F\u015F"),
			("vi", LatinScriptBucket.Slow,
				"\u1EA1\u1EA3\u1EA5\u1EA7\u1EA9\u1EAB\u1EAD\u1EAF\u1EB1\u1EB3\u1EB5\u1EB7\u1EB9\u1EBB\u1EBD\u1EBF\u1EC1\u1EC3\u1EC5\u1EC7"),
			("de", LatinScriptBucket.Mid, "\u00DF"),
			("sv", LatinScriptBucket.Mid, "\u00E5\u00E4\u00F6"),
			("fi", LatinScriptBucket.Slow, "\u00E4\u00F6"),
			("pt", LatinScriptBucket.Mid, "\u00E3\u00F5\u00E7"),
			("es", LatinScriptBucket.Mid, "\u00F1")
		];

		/// <summary>
		/// The <see cref="TokenClass"/> of every ASCII character, so the common case is one table lookup.
		/// </summary>
		private static readonly byte[] AsciiClasses = BuildAsciiClasses();

		/// <summary>
		/// The bucket of each language in <see cref="Languages"/>, kept in the same order.
		/// </summary>
		private static readonly LatinScriptBucket[] LanguageBuckets;

		/// <summary>
		/// Every stopword of <see cref="Languages"/>, mapped to the bit mask of the languages using it.
		/// </summary>
		/// <remarks>
		/// One lookup per word answers for all 15 languages at once, and a word no stopword starts like leaves
		/// the trie after one or two characters. Thirteen words are shared - <c>que</c> belongs to Spanish,
		/// French and Portuguese - hence a mask rather than one language.
		/// </remarks>
		private static readonly Trie Stopwords;

		/// <summary>
		/// The longest stopword, above which a word cannot be one and is not looked up at all.
		/// </summary>
		private static readonly int LongestStopword;

		/// <summary>
		/// The <see cref="DiacriticLanguages"/> index of each character that falls back to a language.
		/// </summary>
		private static readonly Dictionary<char, int> DiacriticPriorities;

		/// <summary>
		/// The bucket of each language in <see cref="DiacriticLanguages"/>, kept in the same order.
		/// </summary>
		private static readonly LatinScriptBucket[] DiacriticBuckets;

		static HeuristicTokenizer()
		{
			var buckets = new LatinScriptBucket[Languages.Length];
			var masks = new Dictionary<string, int>(StringComparer.Ordinal);
			var longest = 0;

			for (var language = 0; language < Languages.Length; language++)
			{
				var (_, bucket, words) = Languages[language];
				buckets[language] = bucket;

				foreach (var word in words)
				{
					masks[word] = masks.TryGetValue(word, out var mask) ? mask | (1 << language) : 1 << language;

					if (word.Length > longest)
						longest = word.Length;
				}
			}

			LanguageBuckets = buckets;
			LongestStopword = longest;
			Stopwords = new Trie(masks.Select(pair =>
				new KeyValuePair<string, object?>(pair.Key, pair.Value)));

			var priorities = new Dictionary<char, int>();
			var diacriticBuckets = new LatinScriptBucket[DiacriticLanguages.Length];

			for (var language = 0; language < DiacriticLanguages.Length; language++)
			{
				var (_, bucket, characters) = DiacriticLanguages[language];
				diacriticBuckets[language] = bucket;

				// The first language to claim a character keeps it: shared ones such as `ä` belong to the
				// language earlier in the list, and only the earlier one can be the fallback's answer.
				foreach (var character in characters)
					priorities.TryAdd(character, language);
			}

			DiacriticPriorities = priorities;
			DiacriticBuckets = diacriticBuckets;
		}

		/// <summary>
		/// Estimates the token count of a text.
		/// </summary>
		/// <param name="text">The text to estimate.</param>
		/// <returns>The estimate, or 0 for null or empty text.</returns>
		public static int Estimate(string? text)
		{
			return text is null ? 0 : Estimate(text.AsSpan());
		}

		/// <summary>
		/// Estimates the token count of a text.
		/// </summary>
		/// <param name="text">The text to estimate.</param>
		/// <returns>The estimate, or 0 for empty text.</returns>
		/// <remarks>
		/// Two passes: one over every character to count units, one over the first
		/// <see cref="VoteSampleLength"/> characters to pick the Latin bucket. A text without Latin letters
		/// skips the second one entirely, which is what keeps Chinese and code cheap.
		/// </remarks>
		public static int Estimate(ReadOnlySpan<char> text)
		{
			if (text.IsEmpty)
				return 0;

			Span<int> units = stackalloc int[TokenClassCount];
			Accumulate(text, units);

			var scaled = 0L;

			for (var tokenClass = 1; tokenClass < TokenClassCount; tokenClass++)
				scaled += ClassPrices[tokenClass] * units[tokenClass];

			if (units[(int)TokenClass.Latin] > 0)
				scaled += LatinPrice(DecideLatinBucket(text)) * units[(int)TokenClass.Latin];

			// Rounding, not truncation: truncation biases every short string downwards, and most short
			// strings in practice are a handful of tokens.
			return (int)Math.Max(1, Math.Min(RoundHalfToEven(scaled), int.MaxValue));
		}

		/// <summary>
		/// Breaks an estimate down into what each <see cref="TokenClass"/> contributed, for debugging a number
		/// that looks wrong.
		/// </summary>
		/// <param name="text">The text to break down.</param>
		/// <returns>The tokens each class accounts for, in tokens rather than in units.</returns>
		public static IReadOnlyDictionary<TokenClass, double> Explain(ReadOnlySpan<char> text)
		{
			var units = new int[TokenClassCount];
			Accumulate(text, units);

			var bucket = DecideLatinBucket(text);
			var explanation = new Dictionary<TokenClass, double>(TokenClassCount);

			for (var tokenClass = 1; tokenClass < TokenClassCount; tokenClass++)
			{
				if (units[tokenClass] == 0)
					continue;

				var price = tokenClass == (int)TokenClass.Latin ? LatinPrice(bucket) : ClassPrices[tokenClass];
				explanation[(TokenClass)tokenClass] = price * (double)units[tokenClass] / PriceScale;
			}

			return explanation;
		}

		/// <summary>
		/// Counts the units of every class in the text, in one pass.
		/// </summary>
		/// <param name="text">The text to count.</param>
		/// <param name="units">The counters, indexed by <see cref="TokenClass"/>.</param>
		private static void Accumulate(ReadOnlySpan<char> text, Span<int> units)
		{
			var length = text.Length;
			var index = 0;

			while (index < length)
			{
				int codePoint;
				int charCount;
				TokenClass tokenClass;

				var current = text[index];

				if (current < AsciiLimit)
				{
					codePoint = current;
					charCount = 1;
					tokenClass = (TokenClass)AsciiClasses[current];
				}
				else
				{
					codePoint = DecodeCodePoint(text, index, out charCount);
					tokenClass = Classify(codePoint);
				}

				switch (tokenClass)
				{
					case TokenClass.Digit:
						units[(int)TokenClass.Digit] += (ConsumeDigitRun(text, ref index) + 2) / 3;
						continue;

					case TokenClass.Space:
					{
						var runLength = 0;
						var weight = 0;

						while (index < length)
						{
							var separator = text[index];

							if (!IsSeparatorRunCharacter(separator))
								break;

							weight += separator == '\t' ? TabWidth : 1;
							runLength++;
							index++;
						}

						if (runLength == 0)
						{
							// A separator that is not part of a run - an em space, say. It is one unit of a
							// run of one, which costs nothing; advancing is what keeps this a loop.
							index += charCount;
						}
						else if (runLength > 1)
						{
							units[(int)TokenClass.Indent] += SeparatorRunUnits(weight);
						}

						continue;
					}

					case TokenClass.Emoji:
						// A variation selector or a keycap combines with the emoji before it and costs nothing.
						if (codePoint is not (VariationSelector16 or CombiningEnclosingKeycap))
							units[(int)TokenClass.Emoji]++;

						index += charCount;
						continue;

					case TokenClass.Newline:
						index += charCount;

						// A carriage return followed by a line feed is one line break, not two.
						if (current == '\r' && index < length && text[index] == '\n')
							index++;

						units[(int)TokenClass.Newline]++;
						continue;

					default:
						units[(int)tokenClass]++;
						index += charCount;
						continue;
				}
			}
		}

		/// <summary>
		/// Consumes a run of decimal digits and returns how many code points it held.
		/// </summary>
		/// <param name="text">The text holding the run.</param>
		/// <param name="index">The position of the run's first digit, advanced past its last one.</param>
		/// <returns>The number of digits in the run.</returns>
		/// <remarks>
		/// Counted in code points rather than UTF-16 units, because a few decimal digit ranges - the
		/// mathematical alphanumerics, for one - live outside the basic plane and would otherwise be twice as
		/// long as they read.
		/// </remarks>
		private static int ConsumeDigitRun(ReadOnlySpan<char> text, ref int index)
		{
			var length = text.Length;
			var count = 0;

			while (index < length)
			{
				var current = text[index];

				if ((uint)(current - '0') <= 9u)
				{
					count++;
					index++;
					continue;
				}

				if (current < AsciiLimit)
					break;

				var codePoint = DecodeCodePoint(text, index, out var charCount);

				if (CharUnicodeInfo.GetUnicodeCategory(codePoint) != UnicodeCategory.DecimalDigitNumber)
					break;

				count++;
				index += charCount;
			}

			return count;
		}

		/// <summary>
		/// Picks the Latin bucket of a text: a stopword vote, then the diacritic fallback.
		/// </summary>
		/// <param name="text">The text to classify.</param>
		/// <returns>The bucket its Latin letters are priced by.</returns>
		/// <remarks>
		/// When no language wins the vote and no exclusive character shows up, the text is not prose - it is
		/// identifiers, paths and numbers, which are English in practice. Guessing <see cref="LatinScriptBucket.Mid"/>
		/// there inflated every structured sample by 45%.
		/// </remarks>
		private static LatinScriptBucket DecideLatinBucket(ReadOnlySpan<char> text)
		{
			var sampleLength = Math.Min(text.Length, VoteSampleLength);
			Span<int> languageHits = stackalloc int[Languages.Length];
			Span<char> word = stackalloc char[LongestStopword];
			var wordCount = 0;
			var earliestDiacritic = int.MaxValue;
			var index = 0;

			while (index < sampleLength)
			{
				var codePoint = DecodeCodePoint(text, index, out var charCount);

				if (!IsLetter(codePoint))
				{
					index += charCount;
					continue;
				}

				var wordLength = 0;
				var overlong = false;
				var cutBySample = false;

				while (true)
				{
					if (index >= sampleLength)
					{
						// Half a word is not a vote, and dropping it keeps the sample independent of where
						// the cut happens to land.
						cutBySample = true;
						break;
					}

					codePoint = DecodeCodePoint(text, index, out charCount);

					if (!IsLetter(codePoint))
						break;

					var lowered = ToLowerCodePoint(codePoint);

					if (lowered is >= 128 and <= char.MaxValue &&
						DiacriticPriorities.TryGetValue((char)lowered, out var priority) &&
						priority < earliestDiacritic)
					{
						earliestDiacritic = priority;
					}

					if (charCount == 1 && wordLength < LongestStopword)
						word[wordLength++] = (char)lowered;
					else
						overlong = true;

					index += charCount;
				}

				if (cutBySample)
					break;

				wordCount++;

				if (overlong)
					continue;

				if (!Stopwords.TryGetLongestMatch(word[..wordLength], 0, out var mask, out var matchedLength) ||
					matchedLength != wordLength)
				{
					continue;
				}

				var languages = (int)mask!;

				for (var language = 0; language < languageHits.Length; language++)
				{
					if ((languages & (1 << language)) != 0)
						languageHits[language]++;
				}
			}

			if (wordCount > 0)
			{
				var bestLanguage = -1;
				var bestHits = 0;

				for (var language = 0; language < languageHits.Length; language++)
				{
					// Strictly greater, so the earlier language - the alphabetically first code - wins a tie.
					if (languageHits[language] > bestHits)
					{
						bestHits = languageHits[language];
						bestLanguage = language;
					}
				}

				if (bestLanguage >= 0 && bestHits >= MinVoteHits &&
					bestHits * 100L >= (long)wordCount * MinVoteSharePercent)
				{
					return LanguageBuckets[bestLanguage];
				}
			}

			if (earliestDiacritic != int.MaxValue)
				return DiacriticBuckets[earliestDiacritic];

			return LatinScriptBucket.Fast;
		}

		/// <summary>
		/// Rounds a scaled price sum to whole tokens, halves to even - the rule Python's <c>round</c> applies.
		/// </summary>
		/// <param name="scaled">The sum of prices, scaled by <see cref="PriceScale"/>.</param>
		/// <returns>The rounded count.</returns>
		private static long RoundHalfToEven(long scaled)
		{
			var whole = scaled / PriceScale;
			var remainder = scaled % PriceScale;
			var doubled = remainder * 2;

			if (doubled > PriceScale || (doubled == PriceScale && (whole & 1) != 0))
				whole++;

			return whole;
		}

		/// <summary>
		/// The price of one Latin letter in a bucket, scaled by <see cref="PriceScale"/>.
		/// </summary>
		/// <param name="bucket">The bucket to price.</param>
		/// <returns>The scaled price of one letter.</returns>
		private static long LatinPrice(LatinScriptBucket bucket)
		{
			return bucket switch
			{
				LatinScriptBucket.Fast => 2_220,
				LatinScriptBucket.Mid => 3_229,
				_ => 4_153
			};
		}

		/// <summary>
		/// Hands out the code point at an index and how many UTF-16 units it occupies.
		/// </summary>
		/// <param name="text">The text to read.</param>
		/// <param name="index">The index of the code point's first unit.</param>
		/// <param name="charCount">1 for a basic-plane code point, 2 for a surrogate pair.</param>
		/// <returns>The code point.</returns>
		private static int DecodeCodePoint(ReadOnlySpan<char> text, int index, out int charCount)
		{
			var current = text[index];

			if (char.IsHighSurrogate(current) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
			{
				charCount = 2;
				return char.ConvertToUtf32(current, text[index + 1]);
			}

			charCount = 1;
			return current;
		}

		/// <summary>
		/// Places a code point in its <see cref="TokenClass"/>.
		/// </summary>
		/// <param name="codePoint">The code point to classify.</param>
		/// <returns>The class whose price the code point pays.</returns>
		/// <remarks>
		/// The order of the tests is load-bearing: separators, emoji and digits win over the Unicode general
		/// category, because a tab is a separator unit, an emoji is priced per code point, and a digit is a
		/// third of a token group. Reordering changes counts.
		/// <para>
		/// Digits are the <c>Nd</c> category only, where the reference counted everything Python calls
		/// <c>isdigit</c> - so a superscript two is punctuation here and a digit there. That is the one
		/// intended deviation, and it costs one token on one text of the calibration corpus.
		/// </para>
		/// </remarks>
		private static TokenClass Classify(int codePoint)
		{
			if (codePoint < AsciiLimit)
				return (TokenClass)AsciiClasses[codePoint];

			if (codePoint == '\u00A0')
				return TokenClass.Space;

			// No Unicode separator lies inside an emoji range, so the cheaper test may run first.
			if (IsInRanges(codePoint, EmojiRanges))
				return TokenClass.Emoji;

			var category = CharUnicodeInfo.GetUnicodeCategory(codePoint);

			if (category is UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator
				or UnicodeCategory.ParagraphSeparator)
			{
				return TokenClass.Space;
			}

			if (category == UnicodeCategory.DecimalDigitNumber)
				return TokenClass.Digit;

			if (category is >= UnicodeCategory.ConnectorPunctuation and <= UnicodeCategory.OtherSymbol)
				return TokenClass.Punct;

			if (IsInRanges(codePoint, CjkRanges))
				return TokenClass.Cjk;

			if (IsInRanges(codePoint, CyrillicRanges))
				return TokenClass.Cyrillic;

			if (IsInRanges(codePoint, GreekRanges))
				return TokenClass.Greek;

			if (IsInRanges(codePoint, SemiticRanges))
				return TokenClass.Semitic;

			if (IsInRanges(codePoint, IndicRanges))
				return TokenClass.Indic;

			// Every remaining letter is priced as Latin: the buckets separate the scripts that matter and one
			// price is cheaper than a table of a hundred scripts nobody counts.
			if (category <= UnicodeCategory.OtherLetter)
				return TokenClass.Latin;

			return TokenClass.Punct;
		}

		/// <summary>
		/// Whether a code point is a letter, which is what makes it part of a word for the stopword vote.
		/// </summary>
		/// <param name="codePoint">The code point to test.</param>
		/// <returns><see langword="true"/> for a Unicode letter.</returns>
		private static bool IsLetter(int codePoint)
		{
			if (codePoint < AsciiLimit)
				return (codePoint | 0x20) is >= 'a' and <= 'z';

			return CharUnicodeInfo.GetUnicodeCategory(codePoint) <= UnicodeCategory.OtherLetter;
		}

		/// <summary>
		/// Lowercases a code point the way the stopword sets are written.
		/// </summary>
		/// <param name="codePoint">The code point to lowercase.</param>
		/// <returns>The lowercase code point, or the original when it has no lowercase form.</returns>
		private static int ToLowerCodePoint(int codePoint)
		{
			if (codePoint < AsciiLimit)
				return codePoint is >= 'A' and <= 'Z' ? codePoint | 0x20 : codePoint;

			if (codePoint <= char.MaxValue)
				return char.ToLowerInvariant((char)codePoint);

			return Rune.ToLowerInvariant(new Rune(codePoint)).Value;
		}

		/// <summary>
		/// Whether a character continues a run of separators - a run is counted, a lone space is not.
		/// </summary>
		/// <param name="character">The character to test.</param>
		/// <returns><see langword="true"/> for a space, tab or non-breaking space.</returns>
		private static bool IsSeparatorRunCharacter(char character)
		{
			return character is ' ' or '\t' or '\u00A0';
		}

		/// <summary>
		/// The indent units a separator run of the given weight costs.
		/// </summary>
		/// <param name="weight">The length of the run in spaces, a tab counting as <see cref="TabWidth"/>.</param>
		/// <returns>One unit for a run a vocabulary merges, and more for a longer one.</returns>
		/// <remarks>
		/// The tail is counted in indent units, so it inherits the price of an indent - about 0.88 tokens
		/// rather than the 1 token per 128 spaces it was measured at. That reads as a 12% discount on a run
		/// long enough to need the tail at all, which is well inside the error of the estimate as a whole.
		/// </remarks>
		private static int SeparatorRunUnits(int weight)
		{
			if (weight <= FreeSeparatorRun)
				return 1;

			var tail = weight - FreeSeparatorRun;
			return 1 + (tail + SeparatorsPerIndentUnit / 2) / SeparatorsPerIndentUnit;
		}

		/// <summary>
		/// Whether a code point lies in any of a script's ranges.
		/// </summary>
		/// <param name="codePoint">The code point to test.</param>
		/// <param name="ranges">The ranges, as pairs of inclusive bounds.</param>
		/// <returns><see langword="true"/> when the code point is inside one of them.</returns>
		private static bool IsInRanges(int codePoint, ReadOnlySpan<int> ranges)
		{
			for (var index = 0; index < ranges.Length; index += 2)
			{
				if (codePoint >= ranges[index] && codePoint <= ranges[index + 1])
					return true;
			}

			return false;
		}

		/// <summary>
		/// Fills <see cref="AsciiClasses"/>.
		/// </summary>
		/// <returns>One class per ASCII character.</returns>
		private static byte[] BuildAsciiClasses()
		{
			var table = new byte[AsciiLimit];

			for (var index = 0; index < AsciiLimit; index++)
			{
				var character = (char)index;

				table[index] = (byte)(character switch
				{
					'\n' or '\r' => TokenClass.Newline,
					' ' or '\t' => TokenClass.Space,
					>= '0' and <= '9' => TokenClass.Digit,
					>= 'a' and <= 'z' => TokenClass.Latin,
					>= 'A' and <= 'Z' => TokenClass.Latin,

					// Everything else is punctuation or a control character, and a control character is
					// priced as punctuation because Python's category test reads it the same way.
					_ => TokenClass.Punct
				});
			}

			return table;
		}

		private static readonly int[] CjkRanges =
		[
			0x4E00, 0x9FFF, // Han
			0x3400, 0x4DBF, // Han, extension A
			0x3040, 0x30FF, // hiragana and katakana
			0xAC00, 0xD7AF, // hangul syllables
			0x31F0, 0x31FF  // katakana phonetic extensions
		];

		private static readonly int[] CyrillicRanges = [0x0400, 0x04FF];

		private static readonly int[] GreekRanges = [0x0370, 0x03FF];

		private static readonly int[] SemiticRanges =
		[
			0x0590, 0x05FF, // Hebrew
			0x0600, 0x06FF, // Arabic
			0x0750, 0x077F, // Arabic supplement
			0x08A0, 0x08FF  // Arabic extended-A
		];

		private static readonly int[] IndicRanges =
		[
			0x0900, 0x0DFF, // Devanagari through Sinhala
			0x0E00, 0x0E7F, // Thai
			0x0E80, 0x0EFF, // Lao
			0x1000, 0x109F, // Myanmar
			0x1780, 0x17FF  // Khmer
		];

		private static readonly int[] EmojiRanges =
		[
			0x1F300, 0x1FAFF, // pictographs, emoticons and the symbols around them
			0x1F000, 0x1F0FF, // mahjong, dominoes and playing cards
			0x2600, 0x27BF,   // miscellaneous symbols and dingbats
			0x2B00, 0x2BFF,   // arrows and geometric shapes used as emoji
			0x1F1E6, 0x1F1FF, // regional indicators - flags
			0x1F3FB, 0x1F3FF, // skin tone modifiers
			0xFE0F, 0xFE0F,   // variation selector-16
			0x20E3, 0x20E3    // combining enclosing keycap
		];
	}
}
