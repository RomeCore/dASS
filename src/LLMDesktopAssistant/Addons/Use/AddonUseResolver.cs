namespace LLMDesktopAssistant.Addons.Use
{
	/// <summary>
	/// Resolves the addon name passed to <c>addon-use</c> against the candidates supplied by the providers.
	/// </summary>
	public static class AddonUseResolver
	{
		/// <summary>
		/// Resolves the addon name.
		/// </summary>
		/// <param name="name">The raw name argument.</param>
		/// <param name="entries">The candidates available to the calling agent.</param>
		/// <param name="registrations">The registered use providers with their qualified prefixes.</param>
		/// <param name="error">The resolution error, or <see langword="null"/>.</param>
		/// <returns>The resolved target, or <see langword="null"/>.</returns>
		public static AddonUseTarget? Resolve(string? name,
			IReadOnlyList<AddonUseCandidate> entries, IReadOnlyList<AddonUseProviderRegistration> registrations,
			out string? error)
		{
			error = null;
			name = name?.Trim() ?? string.Empty;
			if (name.Length == 0)
			{
				error = "The addon name must not be empty.";
				return null;
			}

			var slash = name.IndexOf('/');
			if (slash >= 0)
			{
				var kindKey = name[..slash].Trim().ToLowerInvariant();
				var rest = name[(slash + 1)..].Trim();

				var registration = registrations.FirstOrDefault(r =>
					string.Equals(r.Qualifier, kindKey, StringComparison.OrdinalIgnoreCase));
				if (registration is null)
				{
					if (IsKnownNonInvocableKind(kindKey))
						error = $"Addon kind '{kindKey}' is not invocable. Only {JoinQualifiers(registrations)} can be used via addon-use.";
					else
						error = $"Unknown addon kind '{kindKey}'. Expected {JoinQualifiers(registrations)}.";
					return null;
				}

				if (rest.Length == 0)
				{
					error = $"The addon name after '{kindKey}/' must not be empty.";
					return null;
				}

				var found = FindInProvider(entries, registration.Provider, rest);
				if (found is null)
				{
					error = $"No {registration.Qualifier} addon named '{rest}' is available.";
					return null;
				}

				return new AddonUseTarget { Candidate = found };
			}

			var nameMatches = entries.Where(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
			if (nameMatches.Count == 1)
				return new AddonUseTarget { Candidate = nameMatches[0] };
			if (nameMatches.Count > 1)
			{
				error = BuildAmbiguousError(name, nameMatches, registrations);
				return null;
			}

			var aliasMatches = entries
				.Where(e => e.Aliases.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase)))
				.ToList();
			if (aliasMatches.Count == 1)
				return new AddonUseTarget { Candidate = aliasMatches[0] };
			if (aliasMatches.Count > 1)
			{
				error = BuildAmbiguousError(name, aliasMatches, registrations);
				return null;
			}

			error = $"No addon named '{name}' is available to you.";
			return null;
		}

		private static AddonUseCandidate? FindInProvider(IReadOnlyList<AddonUseCandidate> entries, IAddonUseProvider provider, string token)
		{
			var primary = entries.FirstOrDefault(e => ReferenceEquals(e.Provider, provider) &&
				string.Equals(e.Name, token, StringComparison.OrdinalIgnoreCase));
			if (primary is not null)
				return primary;

			return entries.FirstOrDefault(e => ReferenceEquals(e.Provider, provider) &&
				e.Aliases.Any(a => string.Equals(a, token, StringComparison.OrdinalIgnoreCase)));
		}

		private static string BuildAmbiguousError(string name, IReadOnlyList<AddonUseCandidate> matches,
			IReadOnlyList<AddonUseProviderRegistration> registrations)
		{
			var suggestions = matches
				.Select(e => $"{GetQualifier(registrations, e.Provider)}/{e.Name}")
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.ToList();
			return $"The addon name '{name}' is ambiguous: it matches {string.Join(", ", suggestions)}. " +
				"Call addon-use with a qualified name.";
		}

		private static string GetQualifier(IReadOnlyList<AddonUseProviderRegistration> registrations, IAddonUseProvider provider) =>
			registrations.FirstOrDefault(r => ReferenceEquals(r.Provider, provider))?.Qualifier ?? provider.Kind.ToString().ToLowerInvariant();

		private static string JoinQualifiers(IReadOnlyList<AddonUseProviderRegistration> registrations) =>
			string.Join(", ", registrations.Select(r => $"'{r.Qualifier}'"));

		private static bool IsKnownNonInvocableKind(string key) => key is
			"agents" or "commands" or "context" or "hooks" or "templates" or "help" or "scripts" or "scripts/lua" or "tools";
	}
}
