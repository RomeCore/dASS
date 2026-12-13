using LLMDesktopAssistant.Help;

namespace LLMDesktopAssistant.Tests.Help;

public class HelpPageInfoTests
{
	[Fact]
	public void ValidateProperties_DerivesTheSummaryFromTheOpeningProse()
	{
		var page = new HelpPageInfo
		{
			Name = "tools/scripting",
			Body = """
				# Scripting

				Describes the scripting layer and what it accepts.

				```lua
				print(1)
				```

				- a list item
				"""
		};

		page.ValidateProperties();

		Assert.Equal("Describes the scripting layer and what it accepts.", page.Description);
	}

	[Fact]
	public void ValidateProperties_FlattensInlineMarkup()
	{
		var page = new HelpPageInfo
		{
			Name = "chat",
			Body = "# Chat\n\nSee **agents** and `tools` at [the docs](chat/agents.md).\n"
		};

		page.ValidateProperties();

		Assert.Equal("See agents and tools at the docs.", page.Description);
	}

	[Fact]
	public void ValidateProperties_KeepsADeclaredDescription()
	{
		var page = new HelpPageInfo
		{
			Name = "chat",
			Body = "# Chat\n\nProse.",
			Description = "Declared summary."
		};

		page.ValidateProperties();

		Assert.Equal("Declared summary.", page.Description);
	}

	[Fact]
	public void Clone_ReturnsAnUnfrozenCopyThatKeepsTheDocument()
	{
		var page = new HelpPageInfo
		{
			Name = "chat/agents",
			Body = "# Agents\n\nProse.",
			Locale = "ru-RU"
		};
		page.ValidateProperties();

		var clone = page.Clone();

		Assert.False(clone.IsFrozen);
		Assert.Equal("Prose.", clone.Description);
		Assert.Equal(page.Body, clone.Body);
		Assert.Equal("ru-RU", clone.Locale);

		// The clone is the source's chance to fill what the parse could not know, before it locks itself.
		clone.ImageBaseUri = "avares://LLMDesktopAssistant/Assets/help/";
		clone.Freeze();

		Assert.Throws<InvalidOperationException>(() => clone.ImageBaseUri = null);
	}

	[Fact]
	public void ValidateProperties_LeavesADocumentWithoutProseWithoutASummary()
	{
		var page = new HelpPageInfo
		{
			Name = "chat",
			Body = "# Chat\n\n| a | b |\n|---|---|\n| 1 | 2 |\n"
		};

		page.ValidateProperties();

		Assert.Equal(string.Empty, page.Description);
	}
}
