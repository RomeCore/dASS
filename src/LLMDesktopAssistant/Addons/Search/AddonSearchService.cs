using System.Runtime.CompilerServices;
using System.Text;

namespace LLMDesktopAssistant.Addons.Search
{
	/// <summary>
	/// The default <see cref="IAddonSearchService{T}"/> implementation based on the BM25 ranking function.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The name, the tags and the description of every candidate are indexed as three independent fields
	/// with the <see cref="NameWeight"/>, <see cref="TagsWeight"/> and <see cref="DescriptionWeight"/>
	/// weights: a match in the name is worth more than a match in a tag, and a match in a tag is worth
	/// more than a match in the description. The field scores are summed with the classic BM25 term
	/// saturation (<see cref="Bm25K1"/>) and length normalization (<see cref="Bm25B"/>).
	/// </para>
	/// <para>
	/// A query term matches a document token as a substring, which keeps the service suitable for a live
	/// search ('refac' finds 'refactoring' while the user is still typing). An exact name match gets an
	/// additional <see cref="ExactNameBonus"/> so that an addon named exactly as the query is ranked
	/// above the addons that merely start with it.
	/// </para>
	/// <para>
	/// The tokens of an addon are computed once and cached: the addon itself is frozen after collection,
	/// so only its localized name and description can change, and both are compared before a cached
	/// entry is reused. A scoring pass never materializes the corpus vocabulary - only the tokens that
	/// match a query term reach the term index, so the work is proportional to the matches, not to the
	/// corpus.
	/// </para>
	/// </remarks>
	/// <typeparam name="T">The type of the addon to search.</typeparam>
	public class AddonSearchService<T> : IAddonSearchService<T> where T : AddonBase<T>
	{
		private const double Bm25K1 = 1.2;
		private const double Bm25B = 0.75;
		private const double NameWeight = 3.0;
		private const double TagsWeight = 2.0;
		private const double DescriptionWeight = 1.0;
		private const double ExactNameBonus = 4.0;

		/// <summary>
		/// The tokenized addons, keyed by instance so that the entries die together with the addons.
		/// </summary>
		private static readonly ConditionalWeakTable<T, TokenizedAddon> documentCache = new();

		/// <inheritdoc/>
		public IReadOnlyList<AddonSearchResult<T>> Search(string query, IEnumerable<T> candidates, int maxResults = 10)
		{
			if (string.IsNullOrWhiteSpace(query))
				return [];

			// Repeating a term would score the same token several times, so duplicates collapse first.
			var terms = Tokenize(query).Distinct(StringComparer.Ordinal).ToArray();
			if (terms.Length == 0)
				return [];

			var documents = new List<TokenizedAddon>();
			foreach (var addon in candidates)
				documents.Add(GetDocument(addon));

			if (documents.Count == 0)
				return [];

			var trimmedQuery = query.Trim();
			var scores = new double[documents.Count];
			for (int i = 0; i < documents.Count; i++)
			{
				if (documents[i].Addon.Name.Equals(trimmedQuery, StringComparison.OrdinalIgnoreCase))
					scores[i] = ExactNameBonus;
			}

			ScoreField(NameWeight, terms, documents, static document => document.Name, scores);
			ScoreField(TagsWeight, terms, documents, static document => document.Tags, scores);
			ScoreField(DescriptionWeight, terms, documents, static document => document.Description, scores);

			var results = new List<AddonSearchResult<T>>();
			for (int i = 0; i < documents.Count; i++)
			{
				if (scores[i] <= 0)
					continue;

				results.Add(new AddonSearchResult<T>
				{
					Addon = documents[i].Addon,
					Score = scores[i]
				});
			}

			var ordered = results
				.OrderByDescending(result => result.Score)
				.ThenBy(result => result.Addon.Name, StringComparer.OrdinalIgnoreCase);

			// A non-positive limit means 'no limit'.
			if (maxResults > 0)
				return [.. ordered.Take(maxResults)];

			return [.. ordered];
		}

		/// <summary>
		/// Returns the cached tokenization of the addon, rebuilding it when the localized name or the
		/// localized description no longer match the cached ones.
		/// </summary>
		/// <remarks>
		/// The localized values are resolved by the current locale, so they are the only part of a frozen
		/// addon a cached entry can go stale on. Resolving them on every call costs a lookup; tokenizing
		/// the addon again costs the whole field.
		/// </remarks>
		private static TokenizedAddon GetDocument(T addon)
		{
			var localizedName = addon.NameKey.Value;
			var localizedDescription = addon.DescriptionKey.Value;

			if (documentCache.TryGetValue(addon, out var cached) && cached.Matches(localizedName, localizedDescription))
				return cached;

			var document = new TokenizedAddon(addon, localizedName, localizedDescription);
			documentCache.AddOrUpdate(addon, document);

			return document;
		}

		/// <summary>
		/// Scores one field of every document with the BM25 formula and adds the scores to <paramref name="scores"/>.
		/// </summary>
		/// <remarks>
		/// Two passes over the cached tokens, and neither one touches the corpus vocabulary: the first
		/// collects only the tokens that match a query term together with their document frequency, the
		/// second turns those matches into scores. The BM25 weight of a token depends on the token, not
		/// on the term, so a token matching several terms is scored once and counted per matched term.
		/// </remarks>
		private static void ScoreField(double weight, IReadOnlyList<string> terms,
			IReadOnlyList<TokenizedAddon> documents, Func<TokenizedAddon, IndexedField> selector, double[] scores)
		{
			var documentFrequency = new Dictionary<string, int>(StringComparer.Ordinal);
			var matches = new List<Match>();
			long totalLength = 0;

			for (int i = 0; i < documents.Count; i++)
			{
				var field = selector(documents[i]);
				totalLength += field.Length;

				foreach (var (token, frequency) in field.Terms)
				{
					var matchedTerms = 0;
					for (int termIndex = 0; termIndex < terms.Count; termIndex++)
					{
						if (token.Contains(terms[termIndex], StringComparison.Ordinal))
							matchedTerms++;
					}

					if (matchedTerms == 0)
						continue;

					documentFrequency[token] = documentFrequency.TryGetValue(token, out var frequencyInDocuments)
						? frequencyInDocuments + 1
						: 1;

					matches.Add(new Match(i, token, frequency, matchedTerms, field.Length));
				}
			}

			var averageLength = documents.Count == 0 ? 0.0 : (double)totalLength / documents.Count;

			foreach (var match in matches)
			{
				var frequencyInDocuments = documentFrequency[match.Token];
				var idf = Math.Log(1 + (documents.Count - frequencyInDocuments + 0.5) / (frequencyInDocuments + 0.5));
				var normalization = averageLength <= 0 ? 0 : match.Length / averageLength;
				var termScore = idf * (match.Frequency * (Bm25K1 + 1))
					/ (match.Frequency + Bm25K1 * (1 - Bm25B + Bm25B * normalization));

				scores[match.Document] += match.TermCount * weight * termScore;
			}
		}

		/// <summary>
		/// Splits the specified text into lowercase tokens: a token is a sequence of letters and digits.
		/// </summary>
		private static List<string> Tokenize(string? text)
		{
			if (string.IsNullOrEmpty(text))
				return [];

			var tokens = new List<string>();
			var builder = new StringBuilder(text.Length);

			foreach (var character in text)
			{
				if (char.IsLetterOrDigit(character))
				{
					builder.Append(char.ToLowerInvariant(character));
				}
				else if (builder.Length > 0)
				{
					tokens.Add(builder.ToString());
					builder.Clear();
				}
			}

			if (builder.Length > 0)
				tokens.Add(builder.ToString());

			return tokens;
		}

		/// <summary>
		/// One token of one document that matched at least one query term, kept until the document
		/// frequency of that token is known.
		/// </summary>
		private readonly record struct Match(int Document, string Token, int Frequency, int TermCount, int Length);

		/// <summary>
		/// The tokens of one field: every distinct token with its frequency in the field, plus the total
		/// token count used by the length normalization.
		/// </summary>
		private sealed class IndexedField
		{
			public IndexedField(IEnumerable<string> tokens)
			{
				var frequencies = new Dictionary<string, int>(StringComparer.Ordinal);
				foreach (var token in tokens)
				{
					frequencies[token] = frequencies.TryGetValue(token, out var frequency) ? frequency + 1 : 1;
					Length++;
				}

				Terms = [.. frequencies];
			}

			/// <summary>
			/// Every distinct token of the field with its frequency in that field.
			/// </summary>
			public IReadOnlyList<KeyValuePair<string, int>> Terms { get; }

			/// <summary>
			/// The total token count of the field.
			/// </summary>
			public int Length { get; }
		}

		/// <summary>
		/// The cached, query-independent view of one addon: its tokenized fields and the localized values
		/// those tokens were built from.
		/// </summary>
		private sealed class TokenizedAddon
		{
			public TokenizedAddon(T addon, string localizedName, string localizedDescription)
			{
				Addon = addon;
				LocalizedName = localizedName;
				LocalizedDescription = localizedDescription;
				Name = new IndexedField(Tokenize(addon.Name).Concat(Tokenize(localizedName)));
				Tags = new IndexedField(addon.Tags.SelectMany(Tokenize));
				Description = new IndexedField(Tokenize(addon.Description).Concat(Tokenize(localizedDescription)));
			}

			/// <summary>
			/// The addon the tokens were built from.
			/// </summary>
			public T Addon { get; }

			/// <summary>
			/// The resolved name the cached tokens were built from.
			/// </summary>
			public string LocalizedName { get; }

			/// <summary>
			/// The resolved description the cached tokens were built from.
			/// </summary>
			public string LocalizedDescription { get; }

			/// <summary>
			/// The tokenized name.
			/// </summary>
			public IndexedField Name { get; }

			/// <summary>
			/// The tokenized tags.
			/// </summary>
			public IndexedField Tags { get; }

			/// <summary>
			/// The tokenized description.
			/// </summary>
			public IndexedField Description { get; }

			/// <summary>
			/// Whether the cached tokens were built from exactly these localized values.
			/// </summary>
			public bool Matches(string localizedName, string localizedDescription) =>
				string.Equals(LocalizedName, localizedName, StringComparison.Ordinal)
				&& string.Equals(LocalizedDescription, localizedDescription, StringComparison.Ordinal);
		}
	}
}
