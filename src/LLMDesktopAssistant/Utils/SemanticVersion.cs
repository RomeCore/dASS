using RCParsing;

namespace LLMDesktopAssistant.Utils
{
	/// <summary>
	/// A parsed version with an optional fourth number, pre-release label and build metadata.
	/// </summary>
	public readonly record struct SemanticVersion(int Major, int Minor, int Patch, int? Revision,
		string? PreRelease, string? Build) : IComparable<SemanticVersion>
	{
		/// <summary>
		/// Compares versions component by component, in format order.
		/// </summary>
		/// <param name="other">The version to compare against.</param>
		/// <returns>A negative value, zero or a positive value when this version is less than, equal to or greater than <paramref name="other"/>.</returns>
		public int CompareTo(SemanticVersion other)
		{
			int result = Major.CompareTo(other.Major);
			if (result != 0) return result;

			result = Minor.CompareTo(other.Minor);
			if (result != 0) return result;

			result = Patch.CompareTo(other.Patch);
			if (result != 0) return result;

			result = Nullable.Compare(Revision, other.Revision);
			if (result != 0) return result;

			result = string.Compare(PreRelease, other.PreRelease, StringComparison.Ordinal);
			if (result != 0) return result;

			result = string.Compare(Build, other.Build, StringComparison.Ordinal);
			return result;
		}

		/// <summary>
		/// Determines whether the left version is lower than the right version.
		/// </summary>
		/// <param name="left">The first version to compare.</param>
		/// <param name="right">The second version to compare.</param>
		/// <returns>True when <paramref name="left"/> is lower than <paramref name="right"/>.</returns>
		public static bool operator <(SemanticVersion left, SemanticVersion right)
			=> left.CompareTo(right) < 0;

		/// <summary>
		/// Determines whether the left version is lower than or equal to the right version.
		/// </summary>
		/// <param name="left">The first version to compare.</param>
		/// <param name="right">The second version to compare.</param>
		/// <returns>True when <paramref name="left"/> is lower than or equal to <paramref name="right"/>.</returns>
		public static bool operator <=(SemanticVersion left, SemanticVersion right)
			=> left.CompareTo(right) <= 0;

		/// <summary>
		/// Determines whether the left version is greater than the right version.
		/// </summary>
		/// <param name="left">The first version to compare.</param>
		/// <param name="right">The second version to compare.</param>
		/// <returns>True when <paramref name="left"/> is greater than <paramref name="right"/>.</returns>
		public static bool operator >(SemanticVersion left, SemanticVersion right)
			=> left.CompareTo(right) > 0;

		/// <summary>
		/// Determines whether the left version is greater than or equal to the right version.
		/// </summary>
		/// <param name="left">The first version to compare.</param>
		/// <param name="right">The second version to compare.</param>
		/// <returns>True when <paramref name="left"/> is greater than or equal to <paramref name="right"/>.</returns>
		public static bool operator >=(SemanticVersion left, SemanticVersion right)
			=> left.CompareTo(right) >= 0;

		/// <summary>
		/// Formats the version back into its canonical string form.
		/// </summary>
		/// <returns>The version string without absent optional parts.</returns>
		public override string ToString()
		{
			string numbers = Revision is null ? $"{Major}.{Minor}.{Patch}" : $"{Major}.{Minor}.{Patch}.{Revision.Value}";

			if (PreRelease == null && Build == null)
				return numbers;

			if (PreRelease == null)
				return $"{numbers}+{Build}";

			if (Build == null)
				return $"{numbers}-{PreRelease}";

			return $"{numbers}-{PreRelease}+{Build}";
		}

		private static readonly Parser _parser;

		static SemanticVersion()
		{
			var builder = new ParserBuilder();

			builder.Settings.SkipWhitespacesOptimized();

			builder.CreateToken("number")
				.Number<int>(RCParsing.TokenPatterns.NumberFlags.UnsignedInteger);

			builder.CreateToken("pre-release-label")
				.TextUntil("+");

			builder.CreateToken("build-metadata")
				.CaptureText(b => b.AllText());

			builder.CreateMainRule()
				.Token("number")
				.Optional(b => b
					.Literal('.')
					.Token("number")
					.Transform(v => v[1].Value)
				)
				.Optional(b => b
					.Literal('.')
					.Token("number")
					.Transform(v => v[1].Value)
				)
				.Optional(b => b
					.Literal('.')
					.Token("number")
					.Transform(v => v[1].Value)
				)
				.Optional(b => b
					.Literal('-')
					.Token("pre-release-label")
					.Transform(v => v[1].Value)
				)
				.Optional(b => b
					.Literal('+')
					.Token("build-metadata")
					.Transform(v => v[1].Value)
				)
				.EOF()

				.Transform(v =>
				{
					return new SemanticVersion(
						v[0].TryGetValue<int>(),
						v[1].TryGetValue<int>(),
						v[2].TryGetValue<int>(),
						v[3].TryGetValue<int?>(),
						v[4].TryGetValue<string>()?.Trim(),
						v[5].TryGetValue<string>()?.Trim());
				});

			_parser = builder.Build();
		}

		/// <summary>
		/// Gets the parser used to parse semantic version strings.
		/// </summary>
		public static Parser Parser => _parser;

		/// <summary>
		/// Converts a <see cref="Version"/> to a <see cref="SemanticVersion"/>.
		/// </summary>
		/// <param name="version">The version to convert.</param>
		/// <returns>A new <see cref="SemanticVersion"/>.</returns>
		public static SemanticVersion From(Version version)
		{
			return new SemanticVersion(version.Major, version.Minor, version.Build, version.Revision, null, null);
		}

		/// <summary>
		/// Parses a semantic version string.
		/// </summary>
		/// <param name="version">The version string to parse.</param>
		/// <returns>The parsed <see cref="SemanticVersion"/>.</returns>
		/// <exception cref="FormatException">Thrown when <paramref name="version"/> is not a valid semantic version.</exception>
		public static SemanticVersion Parse(string version)
		{
			try
			{
				return _parser.Parse<SemanticVersion>(version);
			}
			catch (Exception ex)
			{
				throw new FormatException("Invalid semantic version format. See inner exception for details.", ex);
			}
		}

		/// <summary>
		/// Attempts to parse a semantic version string without throwing.
		/// </summary>
		/// <param name="version">The version string to parse.</param>
		/// <param name="result">The parsed version or the default value when parsing fails.</param>
		/// <returns>True when the string was parsed; otherwise false.</returns>
		public static bool TryParse(string version, out SemanticVersion result)
		{
			return _parser.TryParse(version, out result);
		}
	}
}
