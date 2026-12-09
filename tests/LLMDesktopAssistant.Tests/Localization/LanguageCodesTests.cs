using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Tests.Localization;

public class LanguageCodesTests
{
	[Theory]
	[InlineData("", "")]
	[InlineData("iv", "")]
	[InlineData("IV", "")]
	[InlineData("  ", "")]
	[InlineData(" ru-RU ", "ru-RU")]
	[InlineData("en-US", "en-US")]
	public void Normalize_ReturnsInvariantForEmptyAndIv(string code, string expected)
	{
		Assert.Equal(expected, LanguageCodes.Normalize(code));
	}

	[Theory]
	[InlineData("", "iv")]
	[InlineData("iv", "iv")]
	[InlineData("ru-RU", "ru-RU")]
	public void ToDisplay_SpellsOutTheInvariantLocale(string code, string expected)
	{
		Assert.Equal(expected, LanguageCodes.ToDisplay(code));
	}

	[Fact]
	public void Fallbacks_WalksFromMostSpecificToInvariant()
	{
		Assert.Equal(["zh-Hans-CN", "zh-Hans", "zh", ""], LanguageCodes.Fallbacks("zh-Hans-CN"));
	}

	[Fact]
	public void Fallbacks_ForRegionalLanguage()
	{
		Assert.Equal(["ru-RU", "ru", ""], LanguageCodes.Fallbacks("ru-RU"));
	}

	[Fact]
	public void Fallbacks_ForInvariantLanguageIsOnlyTheInvariantLocale()
	{
		Assert.Equal([""], LanguageCodes.Fallbacks(string.Empty));
		Assert.Equal([""], LanguageCodes.Fallbacks("iv"));
	}
}
