using System.ComponentModel;

namespace LLMDesktopAssistant.Localization
{
	/// <summary>
	/// A localization value declared inline as a map of locale code to text instead of a key looked up in a .loc file.
	/// </summary>
	/// <remarks>
	/// The map is resolved through <see cref="LanguageCodes.Fallbacks"/>, the same chain the .loc files use, and
	/// it repeats on every language change, so an instance stays bound to the UI for as long as the card that
	/// shows it lives. An instance is not cached per value: a table belongs to the addon that declared it.
	/// </remarks>
	public sealed class LocaleTableKey : LocaleKeyBase
	{
		private readonly IReadOnlyDictionary<string, string> _entries;
		private string? _cachedValue;
		private bool _isValueCached;

		/// <summary>
		/// Initializes a table key from a map of locale code to text.
		/// </summary>
		/// <param name="entries">The text of each locale, keyed by locale code.</param>
		public LocaleTableKey(IReadOnlyDictionary<string, string> entries) : base(GetDisplayValue(entries))
		{
			var normalized = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (var (code, text) in entries)
			{
				// A duplicate is the declaring parser's business: it reports it, here the first spelling wins.
				normalized.TryAdd(LanguageCodes.Normalize(code), text);
			}

			_entries = normalized;
			LocalizationManager.StaticLanguageChanged += OnStaticLanguageChanged;
		}

		/// <summary>
		/// The text of each locale, keyed by normalized locale code; the invariant locale is the empty string.
		/// </summary>
		internal IReadOnlyDictionary<string, string> Entries => _entries;

		/// <inheritdoc/>
		public override string? RawValue
		{
			get
			{
				if (!_isValueCached)
				{
					_cachedValue = Resolve(_entries, LocalizationManager.Current?.CurrentLanguage);
					_isValueCached = true;
				}

				return _cachedValue;
			}
		}

		/// <inheritdoc/>
		public override event PropertyChangedEventHandler? PropertyChanged;

		/// <summary>
		/// Resolves a locale map for a language, walking the fallback chain of <see cref="LanguageCodes"/>.
		/// </summary>
		/// <param name="entries">The text of each locale, keyed by locale code.</param>
		/// <param name="language">The current language code.</param>
		/// <returns>The matching text, or <see langword="null"/> when nothing matches.</returns>
		public static string? Resolve(IReadOnlyDictionary<string, string> entries, string? language)
		{
			if (entries.Count == 0)
				return null;

			foreach (var code in LanguageCodes.Fallbacks(language))
			{
				if (entries.TryGetValue(code, out var text))
					return text;

				// A map that was not normalized still names the invariant entry 'iv'; the empty spelling wins when both exist.
				if (code.Length == 0 && entries.TryGetValue(LanguageCodes.Invariant, out var spelledInvariant))
					return spelledInvariant;
			}

			return null;
		}

		/// <summary>
		/// Picks the text a card shows when the current language has no entry: the invariant one, or the first
		/// locale alphabetically so that a map without an invariant is still readable.
		/// </summary>
		private static string GetDisplayValue(IReadOnlyDictionary<string, string> entries)
		{
			var invariant = entries.FirstOrDefault(entry => LanguageCodes.Normalize(entry.Key).Length == 0).Value;
			if (!string.IsNullOrEmpty(invariant))
				return invariant;

			foreach (var code in entries.Keys.OrderBy(code => code, StringComparer.Ordinal))
			{
				if (!string.IsNullOrWhiteSpace(entries[code]))
					return entries[code];
			}

			return string.Empty;
		}

		private void OnStaticLanguageChanged(object? sender, string language)
		{
			_isValueCached = false;
			_cachedValue = null;
			PropertyChanged?.Invoke(this, _cachedValuePropertyChangedArgs);
			PropertyChanged?.Invoke(this, _cachedRawValuePropertyChangedArgs);
		}
	}
}
