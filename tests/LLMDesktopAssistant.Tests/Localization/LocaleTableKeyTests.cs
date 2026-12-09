using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Tests.Localization;

public class LocaleTableKeyTests
{
	private static Dictionary<string, string> Map(params (string Code, string Text)[] entries)
	{
		var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (var (code, text) in entries)
			map[code] = text;

		return map;
	}

	[Fact]
	public void Resolve_PrefersExactCode()
	{
		var entries = Map(("", "invariant"), ("ru", "neutral"), ("ru-RU", "regional"));

		Assert.Equal("regional", LocaleTableKey.Resolve(entries, "ru-RU"));
	}

	[Fact]
	public void Resolve_FallsBackToLanguageWithoutRegion()
	{
		var entries = Map(("", "invariant"), ("ru", "neutral"), ("en-US", "english"));

		Assert.Equal("neutral", LocaleTableKey.Resolve(entries, "ru-RU"));
	}

	[Fact]
	public void Resolve_WalksEveryStepOfTheLanguageChain()
	{
		var entries = Map(("", "invariant"), ("zh", "chinese"), ("zh-Hans", "simplified"));

		Assert.Equal("simplified", LocaleTableKey.Resolve(entries, "zh-Hans-CN"));
		Assert.Equal("chinese", LocaleTableKey.Resolve(entries, "zh-Hant-TW"));
	}

	[Fact]
	public void Resolve_FallsBackToInvariant()
	{
		var entries = Map(("", "invariant"), ("ru-RU", "regional"));

		Assert.Equal("invariant", LocaleTableKey.Resolve(entries, "en-US"));
	}

	[Fact]
	public void Resolve_InvariantLanguageTakesInvariantEntry()
	{
		var entries = Map(("", "invariant"), ("ru-RU", "regional"));

		Assert.Equal("invariant", LocaleTableKey.Resolve(entries, string.Empty));
		Assert.Equal("invariant", LocaleTableKey.Resolve(entries, "iv"));
	}

	[Fact]
	public void Resolve_ReturnsNullWhenNothingMatches()
	{
		var entries = Map(("ru-RU", "regional"));

		Assert.Null(LocaleTableKey.Resolve(entries, "en-US"));
	}

	[Fact]
	public void Resolve_ReturnsNullForEmptyMap()
	{
		Assert.Null(LocaleTableKey.Resolve(Map(), "ru-RU"));
	}

	[Fact]
	public void Key_PrefersInvariantEntry()
	{
		var key = new LocaleTableKey(Map(("", "invariant"), ("ru-RU", "regional")));

		Assert.Equal("invariant", key.Key);
	}

	[Fact]
	public void Key_WithoutInvariantEntry_TakesFirstLocaleAlphabetically()
	{
		var key = new LocaleTableKey(Map(("ru-RU", "regional"), ("de-DE", "german")));

		Assert.Equal("german", key.Key);
	}

	[Fact]
	public void Constructor_NormalizesTheIvSpellingToTheInvariantEntry()
	{
		var key = new LocaleTableKey(Map(("iv", "invariant")));

		Assert.Equal("invariant", key.Key);
		Assert.Equal("invariant", LocaleTableKey.Resolve(
			new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["iv"] = "invariant" },
			"en-US"));
	}
}
