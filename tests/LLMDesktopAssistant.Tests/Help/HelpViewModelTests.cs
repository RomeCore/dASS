using System.Reflection;
using LLMDesktopAssistant.Help;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Tests.Help;

public class HelpViewModelTests
{
	private const string ImageBase = "avares://LLMDesktopAssistant/Assets/help/";

	[Fact]
	public void LinkClicked_NavigatesFromRootDocument()
	{
		var viewModel = CreateViewModel(out _);
		viewModel.SelectedNode = FindNode(viewModel.RootNodes, "getting-started");

		Assert.True(viewModel.LinkClicked(new Uri("chat.md", UriKind.Relative)));
		Assert.Equal("chat", viewModel.SelectedNode?.NodePath);
	}

	[Fact]
	public void LinkClicked_NavigatesFromRootDocumentToNestedDocument()
	{
		var viewModel = CreateViewModel(out _);
		viewModel.SelectedNode = FindNode(viewModel.RootNodes, "getting-started");

		Assert.True(viewModel.LinkClicked(new Uri("chat/agents.md", UriKind.Relative)));
		Assert.Equal("chat/agents", viewModel.SelectedNode?.NodePath);
	}

	[Fact]
	public void LinkClicked_ResolvesSiblingRelativeToCurrentDocument()
	{
		var viewModel = CreateViewModel(out _);
		viewModel.SelectedNode = FindNode(viewModel.RootNodes, "tools/metatools");

		Assert.True(viewModel.LinkClicked(new Uri("scripting.md", UriKind.Relative)));
		Assert.Equal("tools/scripting", viewModel.SelectedNode?.NodePath);
	}

	[Fact]
	public void LinkClicked_ResolvesParentRelativeToCurrentDocument()
	{
		var viewModel = CreateViewModel(out _);
		viewModel.SelectedNode = FindNode(viewModel.RootNodes, "tools/metatools");

		Assert.True(viewModel.LinkClicked(new Uri("../tools.md", UriKind.Relative)));
		Assert.Equal("tools", viewModel.SelectedNode?.NodePath);
	}

	[Fact]
	public void LinkClicked_StripsFragment()
	{
		var viewModel = CreateViewModel(out _);
		viewModel.SelectedNode = FindNode(viewModel.RootNodes, "getting-started");

		Assert.True(viewModel.LinkClicked(new Uri("chat.md#intro", UriKind.Relative)));
		Assert.Equal("chat", viewModel.SelectedNode?.NodePath);
	}

	[Fact]
	public void LinkClicked_ReturnsFalseForAbsoluteUri()
	{
		var viewModel = CreateViewModel(out _);
		viewModel.SelectedNode = FindNode(viewModel.RootNodes, "getting-started");

		Assert.False(viewModel.LinkClicked(new Uri("https://example.com/page.md")));
	}

	[Fact]
	public void LinkClicked_ReturnsFalseForUnknownDocument()
	{
		var viewModel = CreateViewModel(out _);
		viewModel.SelectedNode = FindNode(viewModel.RootNodes, "getting-started");

		Assert.False(viewModel.LinkClicked(new Uri("unknown.md", UriKind.Relative)));
	}

	[Theory]
	[InlineData("![a](assets/img.png)", "getting-started", "![a](avares://LLMDesktopAssistant/Assets/help/assets/img.png)")]
	[InlineData("![a](img.png)", "chat/agents", "![a](avares://LLMDesktopAssistant/Assets/help/chat/img.png)")]
	[InlineData("![a](sub/img.png)", "chat/agents", "![a](avares://LLMDesktopAssistant/Assets/help/chat/sub/img.png)")]
	[InlineData("![a](../assets/img.png)", "chat/agents", "![a](avares://LLMDesktopAssistant/Assets/help/assets/img.png)")]
	[InlineData("![a](chat/photo.jpg)", "getting-started", "![a](avares://LLMDesktopAssistant/Assets/help/chat/photo.jpg)")]
	[InlineData("![a](assets/anim.gif)", "getting-started", "![a](avares://LLMDesktopAssistant/Assets/help/assets/anim.gif)")]
	[InlineData("![a](assets/icon.svg)", "getting-started", "![a](avares://LLMDesktopAssistant/Assets/help/assets/icon.svg)")]
	[InlineData("![a](assets/img.webp)", "getting-started", "![a](avares://LLMDesktopAssistant/Assets/help/assets/img.webp)")]
	[InlineData("[link](chat.md)", "getting-started", "[link](chat.md)")]
	[InlineData("![a](https://example.com/x.png)", "getting-started", "![a](https://example.com/x.png)")]
	public void ReplaceImageLinks(string input, string pagePath, string expected)
	{
		var page = CreatePage(pagePath, imageBase: ImageBase);

		var method = typeof(HelpViewModel).GetMethod("ReplaceImageLinks",
			BindingFlags.NonPublic | BindingFlags.Static);
		var result = (string)method!.Invoke(null, [input, page])!;

		Assert.Equal(expected, result);
	}

	[Fact]
	public void ReplaceImageLinks_KeepsLinksOfAPageWithoutBaseUri()
	{
		var page = CreatePage("getting-started");

		var method = typeof(HelpViewModel).GetMethod("ReplaceImageLinks",
			BindingFlags.NonPublic | BindingFlags.Static);
		var result = (string)method!.Invoke(null, ["![a](assets/img.png)", page])!;

		Assert.Equal("![a](assets/img.png)", result);
	}

	[Fact]
	public void AddingPage_KeepsTheExistingNodes()
	{
		var viewModel = CreateViewModel(out var pages);
		var tools = FindNode(viewModel.RootNodes, "tools");

		pages.Add(CreatePage("chat/prompts", title: "Prompts"));

		Assert.Same(tools, FindNode(viewModel.RootNodes, "tools"));
		Assert.Equal("Prompts", FindNode(viewModel.RootNodes, "chat/prompts")?.TitleKey.Value);
	}

	[Fact]
	public void RemovingPage_PrunesTheCategoryItLeavesEmpty()
	{
		var viewModel = CreateViewModel(out var pages);

		pages.Remove(FindPage(pages, "tools/metatools"));
		Assert.NotNull(FindNode(viewModel.RootNodes, "tools"));

		pages.Remove(FindPage(pages, "tools/scripting"));
		Assert.NotNull(FindNode(viewModel.RootNodes, "tools"));

		pages.Remove(FindPage(pages, "tools"));
		Assert.Null(FindNode(viewModel.RootNodes, "tools"));
	}

	[Fact]
	public void RemovingPage_KeepsTheCategoryThatStillHasChildren()
	{
		var viewModel = CreateViewModel(out var pages);
		var chat = FindNode(viewModel.RootNodes, "chat");

		pages.Remove(FindPage(pages, "chat/agents"));

		Assert.Same(chat, FindNode(viewModel.RootNodes, "chat"));
		Assert.Null(FindNode(viewModel.RootNodes, "chat/agents"));
	}

	[Fact]
	public void AddingBetterLocaleVariant_ReplacesTheShownPage()
	{
		var pages = new RangeObservableCollection<HelpPageInfo>
		{
			CreatePage("getting-started", body: "# Fremd", locale: "zz-ZZ")
		};

		var viewModel = CreateViewModel(pages);
		viewModel.SelectedNode = FindNode(viewModel.RootNodes, "getting-started");
		Assert.Equal("# Fremd", viewModel.MarkdownText);

		pages.Add(CreatePage("getting-started", body: "# Neutral"));

		Assert.Equal("# Neutral", viewModel.MarkdownText);
		Assert.True(FindNode(viewModel.RootNodes, "getting-started")!.HasPage);
	}

	[Fact]
	public void RemovingNeutralVariant_FallsBackToTheRemainingOne()
	{
		var viewModel = CreateViewModel(out var pages);
		pages.Add(CreatePage("getting-started", body: "# Fremd", locale: "zz-ZZ"));

		viewModel.SelectedNode = FindNode(viewModel.RootNodes, "getting-started");
		Assert.Equal("# Getting started", viewModel.MarkdownText);

		pages.Remove(FindPage(pages, "getting-started"));

		Assert.Equal("# Fremd", viewModel.MarkdownText);
	}

	private static HelpViewModel CreateViewModel(out RangeObservableCollection<HelpPageInfo> pages)
	{
		pages = CreatePages();
		return CreateViewModel(pages);
	}

	private static HelpViewModel CreateViewModel(RangeObservableCollection<HelpPageInfo> pages)
	{
		var view = new ReadOnlyObservableCollection<HelpPageInfo>(pages);
		return AppSettingsLock.Lock(_ => new HelpViewModel(view));
	}

	private static RangeObservableCollection<HelpPageInfo> CreatePages()
		=>
		[
			CreatePage("chat", body: "# Chat"),
			CreatePage("chat/agents", body: "# Agents"),
			CreatePage("chat/memory", body: "# Memory"),
			CreatePage("getting-started", body: "# Getting started"),
			CreatePage("tools", body: "# Tools"),
			CreatePage("tools/metatools", body: "# Meta tools"),
			CreatePage("tools/scripting", body: "# Scripting")
		];

	private static HelpPageInfo CreatePage(string path, string? title = null, string? body = null,
		string locale = "", string? imageBase = null)
	{
		var page = new HelpPageInfo
		{
			Name = path,
			Body = body ?? $"# {path.Split('/')[^1]}",
			Locale = locale,
			ImageBaseUri = imageBase
		};

		if (title is not null)
			page.NameKey = Locale.GetConstKey(title);

		return page;
	}

	private static HelpPageInfo FindPage(RangeObservableCollection<HelpPageInfo> pages, string path)
		=> pages.First(page => page.PagePath == path && page.Locale.Length == 0);

	private static HelpPageNode? FindNode(IEnumerable<HelpPageNode> nodes, string path)
	{
		foreach (var node in nodes)
		{
			if (string.Equals(node.NodePath, path, StringComparison.Ordinal))
				return node;

			if (FindNode(node.Children, path) is { } found)
				return found;
		}

		return null;
	}
}
