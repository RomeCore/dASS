using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents.SubAgents;
using LLMDesktopAssistant.LLM.Services.Prompting;
using LLMDesktopAssistant.Prompting;
using LLMDesktopAssistant.Prompting.Context.AddonItems;
using LLMDesktopAssistant.Prompting.Context.Providers.Skills;
using LLMDesktopAssistant.Prompting.Footprints;
using LLMDesktopAssistant.Prompting.Management;
using LLMDesktopAssistant.Prompting.Skills;
using LLMDesktopAssistant.Tools;
using LLTSharp;
using LLTSharp.Locale;
using LLTSharp.Metadata;
using LLTSharp.Metadata.Types;

namespace LLMDesktopAssistant.Tests.Prompting;

/// <summary>
/// Serves the embedded prompt templates without booting the application, so a test can render a section the
/// same way a chat does.
/// </summary>
internal sealed class EmbeddedTemplateLibraryAccessor : ITemplateLibraryAccessor
{
	private static readonly LanguageMetadata _invariant = new(new LanguageCode("iv"));

	public EmbeddedTemplateLibraryAccessor()
	{
		Library = [];
		Library.SetLanguageFallbackScheme(new HierarchicalLanguageFallbackScheme(LanguageCode.Invariant));

		var parser = new TemplateAddonParser();
		var assembly = typeof(ITemplateLibraryAccessor).Assembly;

		foreach (var resource in assembly.GetManifestResourceNames()
			.Where(name => name.EndsWith(".llt", StringComparison.Ordinal)))
		{
			using var stream = assembly.GetManifestResourceStream(resource);
			if (stream is null)
				continue;

			using var reader = new StreamReader(stream);
			Library.AddRange(parser.Parse(reader.ReadToEnd(), "llt"));
		}
	}

	public TemplateLibrary Library { get; }

	public ITemplate GetTemplate(string id, params IMetadata[] metadata) => GetTextTemplate(id, metadata);

	public ITextTemplate GetTextTemplate(string id, params IMetadata[] metadata)
	{
		var found = Library.TryRetrieveBestAllWithFallback([new TemplateIdentifierMetadata(id), _invariant])
			?.LastOrDefault();

		return found as ITextTemplate
			?? throw new KeyNotFoundException($"No text template '{id}' in the embedded templates.");
	}

	public IMessagesTemplate GetMessagesTemplate(string id, params IMetadata[] metadata) =>
		throw new NotSupportedException("The footprint tests render text templates only.");
}

/// <summary>
/// Tests of the per-addon footprint ladder and of the section accounting it feeds.
/// </summary>
/// <remarks>
/// The numbers come from the real templates, because the whole point of the ladder is that a rung is the text
/// the prompt pays for: a test against a hand-written string would not notice a template change.
/// </remarks>
[Collection("Prompting")]
public class AddonFootprintTests
{
	private static readonly ITemplateLibraryAccessor _templates = new EmbeddedTemplateLibraryAccessor();
	private static readonly AddonFragments _fragments = new(_templates);
	private static readonly AddonPromptItemFactory _items = new();

	private static AddonFootprintService Service() => new(_fragments, _items);

	private static SkillInfo Skill(string name, string description, string? body = null,
		SkillInjectionMode injectionMode = SkillInjectionMode.Default) => new()
	{
		Name = name,
		Description = description,
		Body = body ?? string.Empty,
		InjectionMode = injectionMode
	};

	private static SubAgentInfo SubAgent(string name, string description) => new()
	{
		Name = name,
		Description = description
	};

	private static ToolInfo Tool(string name, string description) => new()
	{
		Name = name,
		Description = description
	};

	private static string Text(string name, string description) => $"{name}: {description}";

	[Fact]
	public void SkillLadder_HasFourMonotoneRungs()
	{
		var ladder = Service().ForSkill(Skill("code-review", "Reviews a change for defects"), SkillInjectionMode.Default);

		Assert.Equal(
			[AddonPromptRung.Hidden, AddonPromptRung.Name, AddonPromptRung.Description, AddonPromptRung.Body],
			ladder.Select(entry => entry.Rung));
		Assert.Equal(0, ladder[0].Tokens);

		for (var index = 1; index < ladder.Count; index++)
			Assert.True(ladder[index].Tokens >= ladder[index - 1].Tokens,
				$"rung {ladder[index].Rung} costs {ladder[index].Tokens}, less than {ladder[index - 1].Rung} at {ladder[index - 1].Tokens}");
	}

	[Fact]
	public void SkillLadder_PricesTheBodyEvenWhenTheModeDoesNotInjectIt()
	{
		var body = string.Join(' ', Enumerable.Repeat("instruction", 200));
		var ladder = Service().ForSkill(
			Skill("code-review", "Reviews a change", body, SkillInjectionMode.Default),
			SkillInjectionMode.Default);

		// The body rung prices the body, it does not report the current mode: a row identical to the definition row
		// would answer "what does the body cost" with "nothing".
		Assert.True(ladder[3].Tokens > ladder[2].Tokens,
			$"body rung {ladder[3].Tokens} does not exceed the definition rung {ladder[2].Tokens}");
	}

	[Fact]
	public void SkillLadder_BodyRungDoesNotDependOnTheMode()
	{
		var body = string.Join(' ', Enumerable.Repeat("instruction", 200));
		var service = Service();

		var inactive = service.ForSkill(Skill("code-review", "Reviews a change", body, SkillInjectionMode.Default), SkillInjectionMode.Default);
		var active = service.ForSkill(Skill("code-review", "Reviews a change", body, SkillInjectionMode.Full), SkillInjectionMode.Full);

		Assert.Equal(inactive[3].Tokens, active[3].Tokens);
		Assert.True(active[3].Tokens > active[2].Tokens);
	}

	[Fact]
	public void SubAgentLadder_HasNoBodyRung()
	{
		var ladder = Service().ForSubAgent(SubAgent("code-reviewer", "Reviews a change for defects"));

		Assert.Equal(
			[AddonPromptRung.Hidden, AddonPromptRung.Name, AddonPromptRung.Description],
			ladder.Select(entry => entry.Rung));
		Assert.Equal(0, ladder[0].Tokens);
		Assert.True(ladder[2].Tokens > ladder[1].Tokens);
	}

	[Fact]
	public void ToolLadder_HasNoSeparateDescriptionRung()
	{
		var ladder = Service().ForTool(Tool("fs-read", "Reads a file from the working directory"));

		Assert.Equal(
			[AddonPromptRung.Hidden, AddonPromptRung.Name, AddonPromptRung.Body],
			ladder.Select(entry => entry.Rung));
		Assert.Equal(0, ladder[0].Tokens);
		Assert.True(ladder[2].Tokens > ladder[1].Tokens);
	}

	[Fact]
	public void CurrentRung_FollowsTheResolvedVisibility()
	{
		Assert.Equal(AddonPromptRung.Hidden, AddonFootprintService.CurrentRung(AddonVisibility.Hidden, AddonPromptRung.Body));
		Assert.Equal(AddonPromptRung.Name, AddonFootprintService.CurrentRung(AddonVisibility.NameAnnounced, AddonPromptRung.Body));
		Assert.Equal(AddonPromptRung.Body, AddonFootprintService.CurrentRung(AddonVisibility.Visible, AddonPromptRung.Body));

		// A visible skill whose mode does not inject the body pays for the definition rung, not the body rung.
		Assert.Equal(AddonPromptRung.Description, AddonFootprintService.CurrentRung(AddonVisibility.Visible, AddonPromptRung.Description));
	}

	[Theory]
	[InlineData(AddonVisibility.Visible, PromptContextMode.Dynamic, AddonVisibility.Visible)]
	[InlineData(AddonVisibility.Visible, PromptContextMode.Static, AddonVisibility.Visible)]
	[InlineData(AddonVisibility.Visible, PromptContextMode.Hybrid, AddonVisibility.Visible)]
	[InlineData(AddonVisibility.NameAnnounced, PromptContextMode.Dynamic, AddonVisibility.NameAnnounced)]
	[InlineData(AddonVisibility.NameAnnounced, PromptContextMode.Static, AddonVisibility.NameAnnounced)]
	[InlineData(AddonVisibility.NameAnnounced, PromptContextMode.Hybrid, AddonVisibility.NameAnnounced)]
	[InlineData(AddonVisibility.Hidden, PromptContextMode.Dynamic, AddonVisibility.Hidden)]
	[InlineData(AddonVisibility.Hidden, PromptContextMode.Static, AddonVisibility.Hidden)]
	[InlineData(AddonVisibility.Hidden, PromptContextMode.Hybrid, AddonVisibility.Hidden)]
	[InlineData(AddonVisibility.Adaptive, PromptContextMode.Dynamic, AddonVisibility.Hidden)]
	[InlineData(AddonVisibility.Adaptive, PromptContextMode.Static, AddonVisibility.Hidden)]
	[InlineData(AddonVisibility.Adaptive, PromptContextMode.Hybrid, AddonVisibility.NameAnnounced)]
	public void Visibility_ResolvesByPromptMode(AddonVisibility setting, PromptContextMode mode,
		AddonVisibility expected)
	{
		Assert.Equal(expected, AddonPromptVisibility.For(setting, mode));
	}

	[Fact]
	public void RenderedSection_AccountsForItsScaffolding()
	{
		var renderer = new SkillsStateRenderer(_templates, _fragments);
		var state = new SkillsSectionState
		{
			Items =
			[
				new SkillItem { Name = "code-review", Description = "Reviews a change for defects", Path = "skills/code-review/SKILL.md" },
				new SkillItem { Name = "grilling", Description = "Grills the user about a plan", Path = "skills/grilling/SKILL.md" }
			]
		};

		var text = renderer.Render(state).Text;
		var items = _fragments.RenderSkills(state.Items);
		var section = PromptSectionFootprint.Compute(text, items, []);

		// The section owns its wrapper once, and the items arrive already rendered.
		Assert.Equal(1, Occurrences(text, "<available_skills>"));
		Assert.Equal(2, Occurrences(text, "<skill>"));

		Assert.True(section.Scaffolding >= 0,
			$"scaffolding {section.Scaffolding} is negative: total {section.Total}, items {section.Items}");
		Assert.True(section.Items + section.Names + section.Scaffolding == section.Total);
		Assert.True(section.Items <= section.Total);
	}

	[Fact]
	public void NameLines_AreRenderedOnTheirOwn()
	{
		var line = _fragments.RenderNameLine("fs-read");

		Assert.Contains("fs-read", line);
		Assert.DoesNotContain("<", line);
		Assert.True(LLMDesktopAssistant.Utils.Language.HeuristicTokenizer.Estimate(line) > 0);
	}

	private static int Occurrences(string text, string value)
	{
		var count = 0;
		var index = text.IndexOf(value, StringComparison.Ordinal);

		while (index >= 0)
		{
			count++;
			index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal);
		}

		return count;
	}}

