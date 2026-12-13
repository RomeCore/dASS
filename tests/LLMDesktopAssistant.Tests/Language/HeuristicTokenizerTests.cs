using System.Text;
using LLMDesktopAssistant.Utils.Language;

namespace LLMDesktopAssistant.Tests.Language;

public class HeuristicTokenizerTests
{
	[Fact]
	public void Estimate_IsZeroForEmptyText()
	{
		Assert.Equal(0, HeuristicTokenizer.Estimate(string.Empty));
		Assert.Equal(0, HeuristicTokenizer.Estimate((string?)null));
		Assert.Equal(0, HeuristicTokenizer.Estimate(ReadOnlySpan<char>.Empty));
	}

	[Theory]
	[InlineData("🚀🔥", 3)]
	[InlineData("Hello, world!", 3)]
	[InlineData("Привет, мир!", 4)]
	[InlineData("{\"id\": 12345, \"name\": \"test\"}", 12)]
	public void Estimate_MatchesTheReferenceSmokeValues(string text, int expected)
	{
		Assert.Equal(expected, HeuristicTokenizer.Estimate(text));
	}

	[Fact]
	public void Estimate_GroupsDigitsByThree()
	{
		// One group, then three: the price of a digit group absorbs the cost of structured text around it.
		Assert.Equal(2, HeuristicTokenizer.Estimate("123"));
		Assert.Equal(4, HeuristicTokenizer.Estimate("123456"));
		Assert.Equal(6, HeuristicTokenizer.Estimate("123456789"));
		Assert.Equal(8, HeuristicTokenizer.Estimate("1234567890"));
	}

	[Fact]
	public void Estimate_TreatsACarriageReturnLineFeedAsOneLineBreak()
	{
		Assert.Equal(HeuristicTokenizer.Estimate("a\nb"), HeuristicTokenizer.Estimate("a\r\nb"));
		Assert.Equal(HeuristicTokenizer.Estimate("a\rb"), HeuristicTokenizer.Estimate("a\nb"));
	}

	[Fact]
	public void Estimate_ChargesForIndentationButNotForASingleSpace()
	{
		// Long enough that the floor of one token does not swallow the difference.
		Assert.Equal(HeuristicTokenizer.Estimate("abcdefghijklmnopqrst"), HeuristicTokenizer.Estimate("abcdefghij klmnopqrst"));
		Assert.True(HeuristicTokenizer.Estimate("abcdefghij    klmnopqrst") > HeuristicTokenizer.Estimate("abcdefghij klmnopqrst"));
	}

	[Fact]
	public void Estimate_ChargesForALongRunOfSeparators()
	{
		// A vocabulary merges a short run into one token, so indentation and padding stay free however the
		// editor aligns it; past 64 spaces it starts charging by length.
		Assert.Equal(
			HeuristicTokenizer.Estimate("a b"),
			HeuristicTokenizer.Estimate("a" + new string(' ', 64) + "b"));
		Assert.Equal(8, HeuristicTokenizer.Estimate("a" + new string(' ', 1024) + "b"));
	}

	[Fact]
	public void Estimate_WeighsATabAsEightSpaces()
	{
		// Measured: a tab costs eight times as much per character as a space at the top of the range.
		Assert.True(HeuristicTokenizer.Estimate(new string('\t', 1024)) > HeuristicTokenizer.Estimate(new string(' ', 1024)));
		Assert.Equal(
			HeuristicTokenizer.Estimate("a" + new string(' ', 64) + "b"),
			HeuristicTokenizer.Estimate("a" + new string('\t', 8) + "b"));
	}

	[Fact]
	public void Estimate_IgnoresAnEmojiModifier()
	{
		Assert.Equal(HeuristicTokenizer.Estimate("❤"), HeuristicTokenizer.Estimate("❤\uFE0F"));
	}

	[Fact]
	public void Estimate_SurvivesLoneSurrogates()
	{
		// Half a surrogate pair is not a code point, but it must not throw - chat text can be cut anywhere.
		Assert.True(HeuristicTokenizer.Estimate("\uD83D") >= 1);
		Assert.True(HeuristicTokenizer.Estimate("a\uDE80b") >= 1);
	}

	[Fact]
	public void Estimate_GrowsWithTheText()
	{
		var text = "The quick brown fox jumps over the lazy dog. ";

		Assert.True(HeuristicTokenizer.Estimate(text) < HeuristicTokenizer.Estimate(text + text));
	}

	[Fact]
	public void Explain_PricesEnglishLettersAtTheFastRate()
	{
		const string text = "The of and is that for with this from was were are be it not which by";

		var explanation = HeuristicTokenizer.Explain(text);

		Assert.Equal(0.2220 * text.Count(char.IsLetter), explanation[TokenClass.Latin], 9);
	}

	[Fact]
	public void Explain_PricesCzechLettersAtTheSlowRate()
	{
		const string text = "Příliš žluťoučký kůň úpěl ďábelské ódy a to je vše.";

		var explanation = HeuristicTokenizer.Explain(text);

		Assert.Equal(0.4153 * text.Count(char.IsLetter), explanation[TokenClass.Latin], 9);
	}

	[Fact]
	public void Explain_PricesStructuredTextAtTheFastRate()
	{
		// No function words and no exclusive diacritics: identifiers, paths and numbers read as English, and
		// guessing a European bucket here is what inflated every structured sample by 45%.
		const string text = "{\"identifier_name\": [1234, 5678], \"path\": \"/var/log/app.log\"}";

		var explanation = HeuristicTokenizer.Explain(text);

		Assert.Equal(0.2220 * text.Count(char.IsLetter), explanation[TokenClass.Latin], 9);
	}

	[Fact]
	public void Explain_AccountsForMostOfTheEstimate()
	{
		var text = new StringBuilder();

		for (var index = 0; index < 40; index++)
			text.Append("Съешь же ещё этих мягких французских булок, да выпей чаю. 42 of 100 — so it goes.\n");

		var explanation = HeuristicTokenizer.Explain(text.ToString());
		var total = explanation.Values.Sum();

		Assert.True(Math.Abs(total - HeuristicTokenizer.Estimate(text.ToString())) <= 1,
			$"the parts ({total:F2}) should add up to the estimate ({HeuristicTokenizer.Estimate(text.ToString())})");
	}
}
