namespace LLMDesktopAssistant.Localization
{
	/// <summary>
	/// The rules of a language code: what the invariant locale is, how it is spelled and the chain a regional
	/// code falls back through.
	/// </summary>
	/// <remarks>
	/// The invariant locale is stored as an empty string - the key of its .loc entries and of its entry in an
	/// inline locale map - and presented as <c>iv</c>, so nothing outside the localization subsystem has to know
	/// the empty spelling. This is the one place the fallback chain is defined; the .loc manager, the inline
	/// maps and the Lua API all read it from here.
	/// </remarks>
	public static class LanguageCodes
	{
		/// <summary>
		/// The code the invariant locale is presented with.
		/// </summary>
		public const string Invariant = "iv";

		/// <summary>
		/// Normalizes a code to the form the store uses: trimmed, with the invariant locale as an empty string.
		/// </summary>
		/// <param name="code">A language code, possibly empty or written as <c>iv</c> in any case.</param>
		/// <returns>The trimmed code, or an empty string for the invariant locale.</returns>
		public static string Normalize(string? code)
		{
			var trimmed = code?.Trim() ?? string.Empty;
			return trimmed.Length == 0 || string.Equals(trimmed, Invariant, StringComparison.OrdinalIgnoreCase)
				? string.Empty
				: trimmed;
		}

		/// <summary>
		/// Normalizes a code for display, where the invariant locale is spelled out instead of being empty.
		/// </summary>
		/// <param name="code">A language code.</param>
		/// <returns>The trimmed code, or <c>iv</c> for the invariant locale.</returns>
		public static string ToDisplay(string? code)
		{
			var normalized = Normalize(code);
			return normalized.Length == 0 ? Invariant : normalized;
		}

		/// <summary>
		/// Enumerates the codes a lookup should try, most specific first: <c>zh-Hans-CN</c>, <c>zh-Hans</c>,
		/// <c>zh</c>, then the invariant locale as an empty string.
		/// </summary>
		/// <param name="code">The language in use, regional or not.</param>
		/// <returns>The fallback chain, ending with the invariant locale.</returns>
		public static IEnumerable<string> Fallbacks(string? code)
		{
			var normalized = Normalize(code);

			while (normalized.Length > 0)
			{
				yield return normalized;

				var separator = normalized.LastIndexOf('-');
				normalized = separator > 0 ? normalized[..separator] : string.Empty;
			}

			yield return string.Empty;
		}
	}
}
