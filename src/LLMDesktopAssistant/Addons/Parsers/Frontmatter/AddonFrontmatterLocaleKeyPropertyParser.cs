using System.Diagnostics.CodeAnalysis;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.StructuredValues;
using LLMDesktopAssistant.StructuredValues.Const;

namespace LLMDesktopAssistant.Addons.Parsers.Frontmatter
{
	/// <summary>
	/// Parses a frontmatter property that is either a localization key or an inline map of locale code to text.
	/// </summary>
	/// <remarks>
	/// A plain string becomes a <see cref="LocaleKey"/>: the text is looked up in the .loc files and the string
	/// itself is the fallback, so an addon can ship one key and let the user override the wording. A mapping
	/// becomes a <see cref="LocaleTableKey"/> and needs no locale file at all. A missing invariant entry is
	/// reported but not fatal: without it a language that has no entry shows the first declared one.
	/// </remarks>
	public class AddonFrontmatterLocaleKeyPropertyParser : AddonFrontmatterPropertyParser<LocaleKeyBase>
	{
		/// <summary>
		/// The shared instance; the parser is stateless.
		/// </summary>
		public static AddonFrontmatterLocaleKeyPropertyParser Instance { get; } = new();

		/// <inheritdoc/>
		public override bool TryParse(ConstNodeValue value, ref AddonDiagnostic? diagnostic, bool require, [NotNullWhen(true)] out LocaleKeyBase result)
		{
			switch (value)
			{
				case ConstNodeStringValue str when !string.IsNullOrWhiteSpace(str.Value):
					result = Locale.GetKey(str.Value.Trim());
					return true;

				case ConstNodeDictionaryValue map:
					return TryParseMap(map, ref diagnostic, require, out result);

				default:
					result = Locale.GetConstKey(string.Empty);
					diagnostic = AddonDiagnostic.Combine(diagnostic, new AddonDiagnostic
					{
						IsFatal = require,
						Messages = ["Expected a localization key or a map of locale code to text"]
					});
					return false;
			}
		}

		private static bool TryParseMap(ConstNodeDictionaryValue map, ref AddonDiagnostic? diagnostic, bool require, [NotNullWhen(true)] out LocaleKeyBase result)
		{
			var entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			var duplicates = new List<string>();

			foreach (var (code, item) in map.Items)
			{
				var text = item.AsString();
				if (string.IsNullOrWhiteSpace(text))
					continue;

				if (!entries.TryAdd(LanguageCodes.Normalize(code), text.Trim()))
					duplicates.Add(code);
			}

			if (entries.Count == 0)
			{
				result = Locale.GetConstKey(string.Empty);
				diagnostic = AddonDiagnostic.Combine(diagnostic, new AddonDiagnostic
				{
					IsFatal = require,
					Messages = ["The locale map declares no text"]
				});
				return false;
			}

			var messages = duplicates
				.Select(code => $"The locale '{code}' is declared twice")
				.ToList();

			if (!entries.ContainsKey(string.Empty))
				messages.Add("The locale map has no invariant entry: a language without its own entry shows the first declared one");

			if (messages.Count > 0)
			{
				diagnostic = AddonDiagnostic.Combine(diagnostic, new AddonDiagnostic
				{
					IsFatal = false,
					Messages = [.. messages]
				});
			}

			result = new LocaleTableKey(entries);
			return true;
		}
	}
}
