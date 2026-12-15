using LLMDesktopAssistant.Utils;
using RCParsing;
using static LLMDesktopAssistant.Addons.AddonCompareVersionRestriction;
using static LLMDesktopAssistant.Addons.AddonCompatibleVersionRestriction;

namespace LLMDesktopAssistant.Addons
{
	/// <summary>
	/// A single condition a version string must satisfy.
	/// </summary>
	public abstract class AddonVersionRestriction
	{
		/// <summary>
		/// Determines if the given version is allowed based on the restriction.
		/// </summary>
		/// <param name="version">The raw version string to check.</param>
		/// <param name="semVer">The parsed version, or null when <paramref name="version"/> is not a semantic version.</param>
		/// <returns>True if the version is allowed, false otherwise.</returns>
		public abstract bool IsVersionAllowed(string version, SemanticVersion? semVer);
	}

	/// <summary>
	/// A conjunction of restrictions; every nested restriction must allow the version.
	/// </summary>
	public class AddonAndVersionRestriction : AddonVersionRestriction
	{
		/// <summary>
		/// The restrictions that must all be satisfied.
		/// </summary>
		public required ImmutableList<AddonVersionRestriction> Restrictions { get; init; }

		/// <inheritdoc/>
		public override bool IsVersionAllowed(string version, SemanticVersion? semVer)
		{
			return Restrictions.All(r => r.IsVersionAllowed(version, semVer));
		}

		public override string ToString()
		{
			return string.Join('&', Restrictions.Select(r => r.ToString()));
		}
	}

	/// <summary>
	/// An ordinal string equality restriction, used for versions that are not valid semantic versions.
	/// </summary>
	public class AddonExactStringVersionRestriction : AddonVersionRestriction
	{
		/// <summary>
		/// The version string that must match exactly.
		/// </summary>
		public required string CompareAgainst { get; init; }

		/// <inheritdoc/>
		public override bool IsVersionAllowed(string version, SemanticVersion? semVer)
		{
			return string.Equals(version, CompareAgainst, StringComparison.Ordinal);
		}

		public override string ToString()
		{
			return $"==={CompareAgainst}";
		}
	}

	/// <summary>
	/// A compatibility restriction requiring the same major (or major and minor) component and a version no older than the target.
	/// </summary>
	public class AddonCompatibleVersionRestriction : AddonVersionRestriction
	{
		/// <summary>
		/// Which leading version components must stay equal to the target.
		/// </summary>
		public enum CompatibilityLevel
		{
			/// <summary>
			/// Major version must be equal, while version must be equal or greater than the target.
			/// </summary>
			Major,

			/// <summary>
			/// Major and minor versions must be equal, while version must be equal or greater than the target.
			/// </summary>
			Minor
		}

		/// <summary>
		/// The version to compare against.
		/// </summary>
		public required SemanticVersion CompareAgainst { get; init; }

		/// <summary>
		/// The level of compatibility to check.
		/// </summary>
		public required CompatibilityLevel Level { get; init; }

		/// <inheritdoc/>
		public override bool IsVersionAllowed(string version, SemanticVersion? semVer)
		{
			if (semVer is null)
				return false;

			var value = semVer.Value;
			if (value.Major != CompareAgainst.Major)
				return false;

			if (Level == CompatibilityLevel.Minor && value.Minor != CompareAgainst.Minor)
				return false;

			return value.CompareTo(CompareAgainst) >= 0;
		}

		public override string ToString()
		{
			var op = Level == CompatibilityLevel.Minor ? "~=" : "^=";
			return op + CompareAgainst.ToString();
		}
	}

	/// <summary>
	/// A comparison against a target semantic version.
	/// </summary>
	public class AddonCompareVersionRestriction : AddonVersionRestriction
	{
		/// <summary>
		/// The comparison applied between the checked version and the target.
		/// </summary>
		public enum CompareOperator
		{
			/// <summary>
			/// Both versions are equal.
			/// </summary>
			Equal,

			/// <summary>
			/// Versions differ.
			/// </summary>
			NotEqual,

			/// <summary>
			/// The checked version is lower than the target.
			/// </summary>
			LessThan,

			/// <summary>
			/// The checked version is lower than or equal to the target.
			/// </summary>
			LessThanOrEqual,

			/// <summary>
			/// The checked version is greater than the target.
			/// </summary>
			GreaterThan,

			/// <summary>
			/// The checked version is greater than or equal to the target.
			/// </summary>
			GreaterThanOrEqual
		}

		/// <summary>
		/// The version to compare against, this version is considered 'right' in the comparison expression.
		/// </summary>
		public required SemanticVersion CompareAgainst { get; init; }

		/// <summary>
		/// The operator to use for the comparison, where left operand is the version being checked and the right operand is the <see cref="CompareAgainst"/> version.
		/// </summary>
		public required CompareOperator Operator { get; init; }

		/// <inheritdoc/>
		public override bool IsVersionAllowed(string version, SemanticVersion? semVer)
		{
			if (semVer == null)
				return false;
			var val = semVer.Value;

			int result = val.Major.CompareTo(CompareAgainst.Major);
			if (result != 0) return IsComparisonResultAllowed(result);

			result = val.Minor.CompareTo(CompareAgainst.Minor);
			if (result != 0) return IsComparisonResultAllowed(result);

			result = val.Patch.CompareTo(CompareAgainst.Patch);
			if (result != 0) return IsComparisonResultAllowed(result);

			if (CompareAgainst.Revision is not null)
			{
				result = Nullable.Compare(val.Revision, CompareAgainst.Revision);
				if (result != 0) return IsComparisonResultAllowed(result);
			}

			if (CompareAgainst.PreRelease is not null)
			{
				result = string.CompareOrdinal(val.PreRelease, CompareAgainst.PreRelease);
				if (result != 0) return IsComparisonResultAllowed(result);
			}

			if (CompareAgainst.Build is not null)
			{
				result = string.CompareOrdinal(val.Build, CompareAgainst.Build);
			}

			return IsComparisonResultAllowed(result);
		}

		private bool IsComparisonResultAllowed(int result)
		{
			return Operator switch
			{
				CompareOperator.Equal => result == 0,
				CompareOperator.NotEqual => result != 0,
				CompareOperator.LessThan => result < 0,
				CompareOperator.LessThanOrEqual => result <= 0,
				CompareOperator.GreaterThan => result > 0,
				CompareOperator.GreaterThanOrEqual => result >= 0,
				_ => false
			};
		}

		public override string ToString()
		{
			var op = Operator switch
			{
				CompareOperator.Equal => "==",
				CompareOperator.NotEqual => "!=",
				CompareOperator.LessThan => "<",
				CompareOperator.LessThanOrEqual => "<=",
				CompareOperator.GreaterThan => ">",
				CompareOperator.GreaterThanOrEqual => ">=",
				_ => "?"
			};
			return op + CompareAgainst.ToString();
		}
	}

	/// <summary>
	/// Represents the OR version restrictions for an addon.
	/// </summary>
	public class AddonVersionRestrictions
	{
		/// <summary>
		/// The alternative restrictions; a version is allowed when any of them allows it.
		/// </summary>
		public required ImmutableList<AddonVersionRestriction> Restrictions { get; init; }

		/// <summary>
		/// Determines if the specified version is allowed based on the restrictions.
		/// </summary>
		/// <param name="version">The version string to check.</param>
		/// <returns>True when at least one restriction allows the version; otherwise false.</returns>
		public bool IsVersionAllowed(string version)
		{
			SemanticVersion? semVer = null;
			if (SemanticVersion.TryParse(version, out var _semVer))
				semVer = _semVer;
			return Restrictions.Any(r => r.IsVersionAllowed(version, semVer));
		}

		public override string ToString()
		{
			return string.Join(" | ", Restrictions.Select(r => r.ToString()));
		}

		private static readonly Parser _parser;

		static AddonVersionRestrictions()
		{
			var builder = new ParserBuilder();

			builder.Settings.SkipWhitespacesOptimized();

			builder.CreateRule("semver")
				.TextUntil('<', '>', '=', '~', '^', '|', ',', '&');

			builder.CreateRule("comparison")
				.LiteralChoice(
					("===", null),
					("==", CompareOperator.Equal),
					("!=", CompareOperator.NotEqual),
					("<", CompareOperator.LessThan),
					("<=", CompareOperator.LessThanOrEqual),
					(">", CompareOperator.GreaterThan),
					(">=", CompareOperator.GreaterThanOrEqual),
					("^=", CompatibilityLevel.Major),
					("~=", CompatibilityLevel.Minor))
				.Rule("semver")
				
				.Transform(v =>
				{
					var op = v[0].Value;
					var comp = v[1].Text.Trim();

					if (op is null)
						return new AddonExactStringVersionRestriction
						{
							CompareAgainst = comp
						};

					SemanticVersion compVer;
					try
					{
						compVer = SemanticVersion.Parse(comp);
					}
					catch (Exception ex)
					{
						throw new SemanticException(v, "Semantic version format is invalid", ex);
					}

					if (op is CompareOperator opCompare)
						return new AddonCompareVersionRestriction
						{
							CompareAgainst = compVer,
							Operator = opCompare
						};

					return new AddonCompatibleVersionRestriction
					{
						CompareAgainst = compVer,
						Level = (CompatibilityLevel)op
					};
				});

			builder.CreateRule("and")
				.OneOrMoreSeparated(b => b.Rule("comparison"), b => b.LiteralChoice('&', ','))

				.Transform(v => v.Count == 1 ? v[0].Value : new AddonAndVersionRestriction
				{
					Restrictions = v.SelectValues<AddonVersionRestriction>().ToImmutableList()
				});

			builder.CreateMainRule("restrictions")
				.OneOrMoreSeparated(b => b.Rule("and"), b => b.Literal('|'))
				.EOF()

				.Transform(v => new AddonVersionRestrictions
				{
					Restrictions = v[0].SelectValues<AddonVersionRestriction>().ToImmutableList()
				});

			builder.CreateRule("dependency")
				.Rule("semver")
				.Optional(b => b.Rule("restrictions"))
				.EOF()

				.Transform(v => new AddonDependency(v[0].Text.Trim(), v[1].TryGetValue<AddonVersionRestrictions>()));

			_parser = builder.Build();
		}

		/// <summary>
		/// Parses a version restriction expression.
		/// </summary>
		/// <param name="input">The restriction expression, for example <c>&gt;=1.0.0 &amp; &lt;2.0.0</c>.</param>
		/// <returns>The parsed restrictions.</returns>
		public static AddonVersionRestrictions Parse(string input)
		{
			return _parser.Parse<AddonVersionRestrictions>(input);
		}

		/// <summary>
		/// Attempts to parse a version restriction expression without throwing.
		/// </summary>
		/// <param name="input">The restriction expression to parse.</param>
		/// <param name="result">The parsed restrictions or null when parsing fails.</param>
		/// <returns>True when the expression was parsed; otherwise false.</returns>
		public static bool TryParse(string input, out AddonVersionRestrictions? result)
		{
			return _parser.TryParse(input, out result);
		}

		/// <summary>
		/// Parses a dependency entry consisting of a name and optional version restrictions.
		/// </summary>
		/// <param name="input">The dependency string to parse.</param>
		/// <returns>The parsed dependency.</returns>
		public static AddonDependency ParseDependency(string input)
		{
			return _parser.ParseRule<AddonDependency>("dependency", input);
		}

		/// <summary>
		/// Attempts to parse a dependency entry without throwing.
		/// </summary>
		/// <param name="input">The dependency string to parse.</param>
		/// <param name="result">The parsed dependency or null when parsing fails.</param>
		/// <returns>True when the string was parsed; otherwise false.</returns>
		public static bool TryParseDependency(string input, out AddonDependency? result)
		{
			return _parser.TryParseRule("dependency", input, out result);
		}
	}
}
