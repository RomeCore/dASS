using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.Sources;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Services.Prompting;
using LLMDesktopAssistant.Prompting;
using LLMDesktopAssistant.Prompting.Context;
using LLMDesktopAssistant.Prompting.Context.AddonItems;
using LLMDesktopAssistant.Prompting.Context.Providers.Skills;
using LLMDesktopAssistant.Prompting.Context.Providers.Tools;
using LLMDesktopAssistant.Prompting.Footprints;
using LLMDesktopAssistant.Tests.Storage;
using LLMDesktopAssistant.Utils;
using LLMDesktopAssistant.Utils.Language;
using Microsoft.Extensions.DependencyInjection;

namespace LLMDesktopAssistant.Tests.Prompting;

/// <summary>
/// Tests of the prompt audit: the read-only anchor scan, the per-section accounting and the per-mode reports.
/// </summary>
/// <remarks>
/// The accounting is asserted against the real templates, because a number that does not match the text the model
/// reads is the only failure that matters here.
/// </remarks>
[Collection("Prompting")]
public class PromptAuditTests
{
	private static readonly ITemplateLibraryAccessor _templates = new EmbeddedTemplateLibraryAccessor();
	private static readonly AddonFragments _fragments = new(_templates);

	/// <summary>
	/// Builds the audit on the real collector: the set it resolves is the one the composer would get, visibility
	/// configuration included, so a section hidden from the agent also disappears from the report.
	/// </summary>
	private static PromptAuditService CreateService(Chat chat, IChatSettingsService chatSettings,
		params IPromptContextProvider[] providers)
	{
		var services = new ServiceCollection();
		services.AddSingleton<IFileAddonAccessor<PromptContextInfo>>(new FakePromptContextAccessor(providers));
		var provider = services.BuildServiceProvider();

		return new PromptAuditService(chatSettings,
			new AgentEffectiveMessagesProvider(chat, chatSettings, new FakeMessageVisibilityService()),
			new PromptContextSetCollector(chatSettings, provider),
			new PromptAnchorLocator(chat, chatSettings),
			_fragments);
	}

	private static PromptStateAnchorMessageData Anchor(Guid agentId, string snapshot, params PromptSectionStateBase[] states) => new()
	{
		Id = 1,
		AgentId = agentId,
		Sections = [.. states],
		Snapshot = snapshot
	};

	[Fact]
	public void Locator_FindsTheAnchorAndWritesNothing()
	{
		var agent = PromptingTestHelpers.CreateAgent();
		var u0 = PromptingTestHelpers.User("u0", 0);
		var pending = PromptingTestHelpers.Assistant(string.Empty, 1);
		var chat = PromptingTestHelpers.CreateChat(u0, pending);
		var locator = new PromptAnchorLocator(chat, new FakeChatSettingsService());

		var missing = locator.Locate(agent);

		Assert.Null(missing.Anchor);
		Assert.Equal(-1, missing.BoundaryIndex);
		Assert.Equal(0, missing.RebaselineIndex);
		Assert.Empty(u0.Message.AdditionalData.GetAll<PromptStateAnchorMessageData>());
		Assert.False(chat.AdditionalData.TryGet<PromptStateAnchorIdCounter>(out _));

		var anchor = Anchor(agent.Id, "core");
		u0.Message.AdditionalData.Add(anchor);

		var found = locator.Locate(agent);

		Assert.Same(anchor, found.Anchor);
		Assert.Equal(0, found.AnchorMessageIndex);
		Assert.Single(u0.Message.AdditionalData.GetAll<PromptStateAnchorMessageData>());
		Assert.False(chat.AdditionalData.TryGet<PromptStateAnchorIdCounter>(out _));
	}

	[Fact]
	public void Locator_IgnoresAnAnchorAtOrBelowTheNewestCheckpoint()
	{
		var agent = PromptingTestHelpers.CreateAgent();
		var u0 = PromptingTestHelpers.User("u0", 0);
		var pending = PromptingTestHelpers.Assistant(string.Empty, 1);
		var chat = PromptingTestHelpers.CreateChat(u0, pending);
		u0.Message.AdditionalData.Add(Anchor(agent.Id, "core"));
		PromptingTestHelpers.AddCheckpoint(u0, ContextCheckpointKind.Shield);

		var location = new PromptAnchorLocator(chat, new FakeChatSettingsService()).Locate(agent);

		Assert.Null(location.Anchor);
		Assert.Equal(0, location.BoundaryIndex);
		Assert.Equal(1, location.RebaselineIndex);
	}

	[Fact]
	public void SkillsAccounting_SplitsItsOwnText()
	{
		var skills = new SkillsStateRenderer(_templates, _fragments);
		var state = new SkillsSectionState
		{
			Items =
			[
				new SkillItem { Name = "code-review", Description = "Reviews a change for defects", Path = "skills/code-review/SKILL.md" },
				new SkillItem { Name = "grilling", Description = "Grills the user about a plan", Path = "skills/grilling/SKILL.md" }
			],
			HiddenNames = ["fs-read"]
		};

		var footprint = new SkillsFootprintProvider(skills, _fragments).Account(state);

		Assert.Equal(HeuristicTokenizer.Estimate(skills.Render(state).Text), footprint.Total);
		Assert.Equal(
			_fragments.RenderSkills(state.Items).Sum(HeuristicTokenizer.Estimate),
			footprint.Items);
		Assert.Equal(
			_fragments.RenderNameLines(state.HiddenNames).Sum(HeuristicTokenizer.Estimate),
			footprint.Names);
		Assert.Equal(footprint.Total, footprint.Items + footprint.Names + footprint.Scaffolding);
		Assert.True(footprint.Scaffolding >= 0);
	}

	[Fact]
	public void ToolsAccounting_CountsTheDefinitionsInTheSectionTotal()
	{
		var tools = new ToolsStateRenderer(_templates, _fragments);
		var state = new ToolsSectionState
		{
			Items =
			[
				new ToolItem { Name = "fs-read", Description = "Reads a file from the working directory", ArgumentSchema = """{"type":"object"}""" }
			],
			HiddenNames = ["fs-write"]
		};

		var footprint = new ToolsFootprintProvider(tools, _fragments).Account(state);
		var textTokens = HeuristicTokenizer.Estimate(tools.Render(state).Text);

		// The system prompt is the text plus the tools, so the definitions are the section's items and are in its total.
		Assert.True(footprint.Items > 0);
		Assert.Equal(textTokens + footprint.Items, footprint.Total);
		Assert.Equal(footprint.Total, footprint.Items + footprint.Names + footprint.Scaffolding);
	}

	[Fact]
	public async Task Dynamic_Report_IsTheLiveHeader()
	{
		var agent = PromptingTestHelpers.CreateAgent();
		var chat = PromptingTestHelpers.CreateChat(
			PromptingTestHelpers.User("u0", 0),
			PromptingTestHelpers.Assistant(string.Empty, 1));
		var service = CreateService(chat, new FakeChatSettingsService(),
			new FakeSection(0, "alpha"), new FakeSection(1, "beta"));

		var report = await service.BuildAsync(agent);

		Assert.Equal(PromptAuditStatus.Live, report.Status);
		Assert.Equal("alpha\nbeta", report.Text);
		Assert.Equal([ "fake-0", "fake-1" ], report.Rows.Select(row => row.Discriminator));
		Assert.Equal(report.Rows.Sum(row => row.Footprint.Total), report.Total);
		Assert.DoesNotContain(report.Rows, row => row.Discriminator == PromptAuditService.SummaryRowDiscriminator);
	}

	[Fact]
	public async Task Static_Report_HasOneRowAndNoSnapshotUntilItExists()
	{
		var agent = PromptingTestHelpers.CreateAgent();
		agent.Context.PromptMode = PromptContextMode.Static;
		var chat = PromptingTestHelpers.CreateChat(
			PromptingTestHelpers.User("u0", 0),
			PromptingTestHelpers.Assistant(string.Empty, 1));
		var service = CreateService(chat, new FakeChatSettingsService(), new FakeSection(0, "live"));

		var missing = await service.BuildAsync(agent);

		Assert.Equal(PromptAuditStatus.SnapshotMissing, missing.Status);
		Assert.Empty(missing.Rows);
		Assert.Equal(string.Empty, missing.Text);

		agent.Context.Snapshot = new SystemPromptSnapshot
		{
			Text = "frozen text",
			Tools = [PromptingTestHelpers.Tool("fs-read")]
		};

		var frozen = await service.BuildAsync(agent);

		Assert.Equal(PromptAuditStatus.Static, frozen.Status);
		Assert.Equal("frozen text", frozen.Text);
		var row = Assert.Single(frozen.Rows);
		Assert.Same(PromptAuditService.StaticRowDiscriminator, row.Discriminator);
		Assert.True(row.Footprint.Items > 0, "the definitions of the frozen tools are part of the section");
		Assert.Equal(row.Footprint.Total, frozen.Total);
	}

	[Fact]
	public async Task Hybrid_Report_KeepsTheFrozenTextAndRendersTheStoredStates()
	{
		var agent = PromptingTestHelpers.CreateAgent();
		agent.Context.PromptMode = PromptContextMode.Hybrid;
		var u0 = PromptingTestHelpers.User("u0", 0);
		var pending = PromptingTestHelpers.Assistant(string.Empty, 1);
		var chat = PromptingTestHelpers.CreateChat(u0, pending);
		var frozen = string.Join(' ', Enumerable.Repeat("instruction", 40));
		u0.Message.AdditionalData.Add(Anchor(agent.Id, frozen, new FakeSectionState { Discriminator = "fake-0" }));
		var service = CreateService(chat, new FakeChatSettingsService(), new FakeSection(0, "fresh text"));

		var report = await service.BuildAsync(agent);

		Assert.Equal(PromptAuditStatus.Anchor, report.Status);
		Assert.Equal(frozen, report.Text);
		Assert.Equal("fake-0", Assert.Single(report.Rows).Discriminator);
		Assert.Equal(report.Rows.Sum(row => row.Footprint.Total), report.Total);
	}

	[Fact]
	public async Task Hybrid_WithoutAnAnchor_IsTheLiveRenderAndSaysSo()
	{
		var agent = PromptingTestHelpers.CreateAgent();
		agent.Context.PromptMode = PromptContextMode.Hybrid;
		var u0 = PromptingTestHelpers.User("u0", 0);
		var pending = PromptingTestHelpers.Assistant(string.Empty, 1);
		var chat = PromptingTestHelpers.CreateChat(u0, pending);
		PromptingTestHelpers.AddCheckpoint(u0, ContextCheckpointKind.Shield);
		var service = CreateService(chat, new FakeChatSettingsService(), new FakeSection(0, "live"));

		var report = await service.BuildAsync(agent);

		Assert.Equal(PromptAuditStatus.AnchorPending, report.Status);
		Assert.Equal("live", report.Text);

		// The audit only reports: it must not pin the anchor the next message is going to create.
		Assert.Empty(u0.Message.AdditionalData.GetAll<PromptStateAnchorMessageData>());
		Assert.False(chat.AdditionalData.TryGet<PromptStateAnchorIdCounter>(out _));
	}

	[Fact]
	public void AnchorReport_WithoutTheAgent_KeepsTheFrozenTextAndHasNoRows()
	{
		var agent = PromptingTestHelpers.CreateAgent();
		var chat = PromptingTestHelpers.CreateChat(
			PromptingTestHelpers.User("u0", 0),
			PromptingTestHelpers.Assistant(string.Empty, 1));
		var service = CreateService(chat, new FakeChatSettingsService(), new FakeSection(0, "fresh text"));
		var frozen = string.Join(' ', Enumerable.Repeat("instruction", 40));
		var anchor = Anchor(agent.Id, frozen, new FakeSectionState { Discriminator = "fake-0" });

		var report = service.BuildForAnchor(null, anchor);

		Assert.Equal(PromptAuditStatus.Anchor, report.Status);
		Assert.Equal(frozen, report.Text);
		Assert.Empty(report.Rows);
		Assert.Equal(0, report.Total);
	}

	[Fact]
	public void AnchorReport_WithTheAgent_RendersTheStoredStates()
	{
		var agent = PromptingTestHelpers.CreateAgent();
		var chat = PromptingTestHelpers.CreateChat(
			PromptingTestHelpers.User("u0", 0),
			PromptingTestHelpers.Assistant(string.Empty, 1));
		var service = CreateService(chat, new FakeChatSettingsService(), new FakeSection(0, "fresh text"));
		var frozen = string.Join(' ', Enumerable.Repeat("instruction", 40));
		var anchor = Anchor(agent.Id, frozen, new FakeSectionState { Discriminator = "fake-0" });

		var report = service.BuildForAnchor(agent, anchor);

		Assert.Equal("fake-0", Assert.Single(report.Rows).Discriminator);
		Assert.Equal(frozen, report.Text);
	}

	[Fact]
	public async Task SummaryRow_ExistsOnlyWhenTheCheckpointIsInForce()
	{
		var agent = PromptingTestHelpers.CreateAgent();
		var u0 = PromptingTestHelpers.User("u0", 0);
		var pending = PromptingTestHelpers.Assistant(string.Empty, 1);
		var chat = PromptingTestHelpers.CreateChat(u0, pending);
		var settings = new FakeChatSettingsService();
		var checkpoint = PromptingTestHelpers.AddCheckpoint(u0, ContextCheckpointKind.Summary);
		checkpoint.Context = "the story so far";
		var service = CreateService(chat, settings, new FakeSection(0, "live"));

		var report = await service.BuildAsync(agent);

		var row = Assert.Single(report.Rows, r => r.Discriminator == PromptAuditService.SummaryRowDiscriminator);
		Assert.Equal(HeuristicTokenizer.Estimate(PromptSummaryBlock.Format("the story so far")), row.Footprint.Total);
		Assert.Equal(report.Rows.Sum(r => r.Footprint.Total), report.Total);

		agent.Context.DisabledFlags = ContextCheckpointKind.Summary;

		var without = await service.BuildAsync(agent);

		Assert.DoesNotContain(without.Rows, r => r.Discriminator == PromptAuditService.SummaryRowDiscriminator);
	}

	/// <summary>
	/// Serves the given providers to the real collector as if they had been discovered from disk.
	/// </summary>
	private sealed class FakePromptContextAccessor(params IPromptContextProvider[] providers)
		: IFileAddonAccessor<PromptContextInfo>
	{
		public ReadOnlyObservableCollection<PromptContextInfo> Addons { get; } = new(providers
			.Select(provider => new PromptContextInfo
			{
				// The name is the addon identity, so two sections must not share it.
				Name = provider is IPromptAnchoredSectionProvider section
					? section.Discriminator
					: provider.GetType().Name,
				Description = provider.GetType().Name,
				Provider = provider,
				Kind = PromptContextProviderKind.Anchored
			})
			.ToList());
	}
}
