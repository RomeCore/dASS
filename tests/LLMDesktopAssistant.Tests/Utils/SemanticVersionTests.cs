using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Tests.Utils
{
	/// <summary>
	/// Covers the semantic version string format, its comparison order and its round-trip formatting.
	/// </summary>
	public class SemanticVersionTests
	{
		[Fact]
		public void Parse_ReadsEveryComponent()
		{
			var version = SemanticVersion.Parse("1.2.3.4-beta.1+build.7");

			Assert.Equal(1, version.Major);
			Assert.Equal(2, version.Minor);
			Assert.Equal(3, version.Patch);
			Assert.Equal(4, version.Revision);
			Assert.Equal("beta.1", version.PreRelease);
			Assert.Equal("build.7", version.Build);
		}

		[Theory]
		[InlineData("1", 1, 0, 0)]
		[InlineData("1.2", 1, 2, 0)]
		[InlineData("1.2.3", 1, 2, 3)]
		public void Parse_FillsMissingNumericPartsWithZero(string input, int major, int minor, int patch)
		{
			var version = SemanticVersion.Parse(input);

			Assert.Equal(major, version.Major);
			Assert.Equal(minor, version.Minor);
			Assert.Equal(patch, version.Patch);
			Assert.Null(version.Revision);
			Assert.Null(version.PreRelease);
			Assert.Null(version.Build);
		}

		[Theory]
		[InlineData("1.2.3", "1.2.3")]
		[InlineData("1.2.3.4", "1.2.3.4")]
		[InlineData("1.2.3-alpha", "1.2.3-alpha")]
		[InlineData("1.2.3+meta", "1.2.3+meta")]
		[InlineData("1.2.3.4-alpha+meta", "1.2.3.4-alpha+meta")]
		public void ToString_RoundTripsTheParsedForm(string input, string expected)
		{
			Assert.Equal(expected, SemanticVersion.Parse(input).ToString());
		}

		[Fact]
		public void CompareTo_OrdersNumericComponents()
		{
			Assert.True(SemanticVersion.Parse("1.0.0").CompareTo(SemanticVersion.Parse("2.0.0")) < 0);
			Assert.True(SemanticVersion.Parse("1.1.0").CompareTo(SemanticVersion.Parse("1.0.0")) > 0);
			Assert.True(SemanticVersion.Parse("1.0.1").CompareTo(SemanticVersion.Parse("1.0.0")) > 0);
			Assert.True(SemanticVersion.Parse("1.0.0.1").CompareTo(SemanticVersion.Parse("1.0.0")) > 0);
		}

		[Fact]
		public void Operators_FollowCompareTo()
		{
			var lower = SemanticVersion.Parse("1.0.0");
			var same = SemanticVersion.Parse("1.0.0");
			var higher = SemanticVersion.Parse("1.0.1");

			Assert.True(lower < higher);
			Assert.True(lower <= higher);
			Assert.True(lower <= same);
			Assert.False(lower > higher);
			Assert.False(lower >= higher);
			Assert.True(higher > lower);
			Assert.True(higher >= lower);
			Assert.True(lower >= same);
			Assert.True(lower == same);
			Assert.True(lower != higher);
		}

		[Fact]
		public void CompareTo_OrdersLabelsAndMetadataOrdinally()
		{
			Assert.True(SemanticVersion.Parse("1.0.0-alpha").CompareTo(SemanticVersion.Parse("1.0.0-beta")) < 0);
			Assert.True(SemanticVersion.Parse("1.0.0+a").CompareTo(SemanticVersion.Parse("1.0.0+b")) < 0);
			Assert.Equal(0, SemanticVersion.Parse("1.0.0").CompareTo(SemanticVersion.Parse("1.0.0")));
		}

		[Theory]
		[InlineData("")]
		[InlineData("not-a-version")]
		[InlineData("1.2.3.4.5")]
		public void TryParse_RejectsMalformedInput(string input)
		{
			Assert.False(SemanticVersion.TryParse(input, out _));
		}

		[Theory]
		[InlineData("")]
		[InlineData("not-a-version")]
		[InlineData("1.2.3.4.5")]
		public void Parse_ThrowsFormatExceptionForMalformedInput(string input)
		{
			Assert.Throws<FormatException>(() => SemanticVersion.Parse(input));
		}

		[Fact]
		public void Parse_AcceptsSurroundingWhitespace()
		{
			var version = SemanticVersion.Parse("  1.2.3  ");

			Assert.Equal(new SemanticVersion(1, 2, 3, null, null, null), version);
		}
	}
}
