using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Utils;
using static LLMDesktopAssistant.Addons.AddonCompareVersionRestriction;
using static LLMDesktopAssistant.Addons.AddonCompatibleVersionRestriction;

namespace LLMDesktopAssistant.Tests.Addons
{
	/// <summary>
	/// Covers parsing and evaluation of addon version restriction expressions.
	/// </summary>
	public class AddonVersionRestrictionsTests
	{
		[Theory]
		[InlineData(">=1.0.0", "1.0.0", true)]
		[InlineData(">=1.0.0", "1.2.0", true)]
		[InlineData(">=1.0.0", "0.9.9", false)]
		[InlineData(">1.0.0", "1.0.0", false)]
		[InlineData(">1.0.0", "1.0.1", true)]
		[InlineData("<=1.0.0", "1.0.0", true)]
		[InlineData("<=1.0.0", "1.0.1", false)]
		[InlineData("<1.0.0", "0.9.9", true)]
		[InlineData("<1.0.0", "1.0.0", false)]
		[InlineData("==1.0.0", "1.0.0", true)]
		[InlineData("==1.0.0", "1.0.1", false)]
		[InlineData("!=1.0.0", "1.0.1", true)]
		[InlineData("!=1.0.0", "1.0.0", false)]
		public void CompareRestriction_EvaluatesOperator(string expression, string version, bool expected)
		{
			Assert.Equal(expected, AddonVersionRestrictions.Parse(expression).IsVersionAllowed(version));
		}

		[Theory]
		[InlineData("^=1.2.3", "1.2.3", true)]
		[InlineData("^=1.2.3", "1.9.0", true)]
		[InlineData("^=1.2.3", "2.0.0", false)]
		[InlineData("^=1.2.3", "0.9.0", false)]
		[InlineData("^=1.2.3", "1.2.2", false)]
		[InlineData("~=1.2.3", "1.2.3", true)]
		[InlineData("~=1.2.3", "1.2.9", true)]
		[InlineData("~=1.2.3", "1.3.0", false)]
		[InlineData("~=1.2.3", "2.2.3", false)]
		[InlineData("~=1.2.3", "1.2.2", false)]
		public void CompatibleRestriction_RespectsLevel(string expression, string version, bool expected)
		{
			Assert.Equal(expected, AddonVersionRestrictions.Parse(expression).IsVersionAllowed(version));
		}

		[Fact]
		public void Parse_ProducesTypedRestrictions()
		{
			var compatible = AddonVersionRestrictions.Parse("^=1.2.3");
			var restriction = Assert.IsType<AddonCompatibleVersionRestriction>(Single(compatible));
			Assert.Equal(CompatibilityLevel.Major, restriction.Level);
			Assert.Equal(SemanticVersion.Parse("1.2.3"), restriction.CompareAgainst);

			var minor = AddonVersionRestrictions.Parse("~=1.2.3");
			var minorRestriction = Assert.IsType<AddonCompatibleVersionRestriction>(Single(minor));
			Assert.Equal(CompatibilityLevel.Minor, minorRestriction.Level);

			var compare = AddonVersionRestrictions.Parse(">=1.2.3");
			var compareRestriction = Assert.IsType<AddonCompareVersionRestriction>(Single(compare));
			Assert.Equal(CompareOperator.GreaterThanOrEqual, compareRestriction.Operator);

			var exact = AddonVersionRestrictions.Parse("===custom-build");
			var exactRestriction = Assert.IsType<AddonExactStringVersionRestriction>(Single(exact));
			Assert.Equal("custom-build", exactRestriction.CompareAgainst);
		}

		[Fact]
		public void ExactStringRestriction_MatchesOrdinalString()
		{
			var restrictions = AddonVersionRestrictions.Parse("===custom-build");

			Assert.True(restrictions.IsVersionAllowed("custom-build"));
			Assert.False(restrictions.IsVersionAllowed("Custom-Build"));
			Assert.False(restrictions.IsVersionAllowed("custom-build-2"));
		}

		[Fact]
		public void AndRestriction_RequiresEveryPart()
		{
			var restrictions = AddonVersionRestrictions.Parse(">=1.0.0 & <2.0.0");

			Assert.Equal(2, Assert.IsType<AddonAndVersionRestriction>(Assert.Single(restrictions.Restrictions)).Restrictions.Count);
			Assert.True(restrictions.IsVersionAllowed("1.5.0"));
			Assert.False(restrictions.IsVersionAllowed("0.9.0"));
			Assert.False(restrictions.IsVersionAllowed("2.0.0"));
		}

		[Fact]
		public void AndRestriction_AcceptsCommaSeparator()
		{
			var restrictions = AddonVersionRestrictions.Parse(">=1.0.0, <2.0.0");

			Assert.True(restrictions.IsVersionAllowed("1.5.0"));
			Assert.False(restrictions.IsVersionAllowed("2.5.0"));
		}

		[Fact]
		public void OrRestriction_AcceptsAnyPart()
		{
			var restrictions = AddonVersionRestrictions.Parse(">=2.0.0 | <1.0.0");

			Assert.True(restrictions.IsVersionAllowed("2.0.0"));
			Assert.True(restrictions.IsVersionAllowed("0.5.0"));
			Assert.False(restrictions.IsVersionAllowed("1.5.0"));
		}

		[Fact]
		public void MixedRestriction_CombinesAndWithinOr()
		{
			var restrictions = AddonVersionRestrictions.Parse(">=1.0.0 & <2.0.0 | >=3.0.0");

			Assert.True(restrictions.IsVersionAllowed("1.5.0"));
			Assert.True(restrictions.IsVersionAllowed("3.1.0"));
			Assert.False(restrictions.IsVersionAllowed("2.5.0"));
		}

		[Fact]
		public void NonSemanticVersion_IsRejectedByCompareRestriction()
		{
			var restrictions = AddonVersionRestrictions.Parse(">=1.0.0");

			Assert.False(restrictions.IsVersionAllowed("not-a-version"));
		}

		[Fact]
		public void TryParse_RejectsInvalidExpression()
		{
			Assert.False(AddonVersionRestrictions.TryParse("not a version", out _));
			Assert.False(AddonVersionRestrictions.TryParse("", out _));
		}

		[Fact]
		public void ParseDependency_ReadsNameAndRestrictions()
		{
			var withRestrictions = AddonDependency.Parse("some-addon >=1.0.0");
			Assert.Equal("some-addon", withRestrictions.DependencyName);
			Assert.NotNull(withRestrictions.VersionRestrictions);
			Assert.True(withRestrictions.VersionRestrictions.IsVersionAllowed("1.2.0"));
			Assert.False(withRestrictions.VersionRestrictions.IsVersionAllowed("0.9.0"));

			var withoutRestrictions = AddonDependency.Parse("some-addon");
			Assert.Equal("some-addon", withoutRestrictions.DependencyName);
			Assert.Null(withoutRestrictions.VersionRestrictions);
		}

		/// <summary>
		/// Unwraps the single AND group a one-part expression parses into.
		/// </summary>
		/// <param name="restrictions">The parsed restrictions.</param>
		/// <returns>The only nested restriction.</returns>
		private static AddonVersionRestriction Single(AddonVersionRestrictions restrictions)
		{
			var single = Assert.Single(restrictions.Restrictions);
			if (single is AddonAndVersionRestriction and)
				return Assert.Single(and.Restrictions);
			return single;
		}
	}
}
