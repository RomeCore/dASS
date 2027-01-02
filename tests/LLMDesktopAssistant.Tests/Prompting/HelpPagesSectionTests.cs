using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.Help;
using LLMDesktopAssistant.LLM.Services.Prompting;
using LLMDesktopAssistant.Prompting.Context;
using LLMDesktopAssistant.Prompting.Context.Providers.HelpPages;

namespace LLMDesktopAssistant.Tests.Prompting;

/// <summary>
/// Tests for the help pages section: the page path deduplication and the section delta.
/// </summary>
[Collection("Prompting")]
public class HelpPagesSectionTests
{
	private sealed class FakeCollector(params HelpPageInfo[] pages) : IAddonSetCollector<HelpPageInfo>
	{
		private readonly AddonSet<HelpPageInfo> _set = new(pages);

		public AddonSet<HelpPageInfo> GetAvailableAddons() => _set;

		public AddonSet<HelpPageInfo> GetAddonsForChat() => _set;

		public AddonSet<HelpPageInfo> GetAddonsForAgent(ChatAgentDescriptor agent) => _set;
	}

	private sealed class FakeStateProvider : IPromptSectionStateProvider<HelpPagesSectionState>
	{
		public HelpPagesSectionState? State { get; init; }

		public Task<HelpPagesSectionState?> CaptureStateAsync(ChatAgentDescriptor agent, CancellationToken cancellationToken = default)
			=> Task.FromResult(State);
	}

	private static HelpPageInfo Page(string path, string locale = "") => new()
	{
		Name = path,
		Locale = locale,
		Description = path
	};

	private static HelpPagesStateProvider CreateStateProvider(params HelpPageInfo[] pages)
		=> new(new FakeCollector(pages));

	private static HelpPagesDeltaProvider CreateDeltaProvider(HelpPagesSectionState? state)
		=> new(new FakeStateProvider { State = state });

	private static PromptContextExecutionContext CreateContext() => MakeContext().ToExecutionContext();

	private static EffectiveChatContext MakeContext() => new()
	{
		Chat = PromptingTestHelpers.CreateChat(),
		Agent = new ChatAgentDescriptor(),
		Messages = [],
		Checkpoints = [],
		EffectiveMessagesStartIndex = 0,
		LastCutIndex = -1,
		LastCheckpointIndex = -1
	};

	private static HelpPagesSectionState State(params string[] pages) => new() { Pages = [.. pages] };

	[Fact]
	public async Task StateProvider_DeduplicatesLocales_AndSortsPaths()
	{
		var provider = CreateStateProvider(
			Page("authoring/tools"),
			Page("addons/skills", "ru-RU"),
			Page("addons/skills"),
			Page("Addons/Packs"));

		var state = await provider.CaptureStateAsync(new ChatAgentDescriptor());

		Assert.NotNull(state);
		Assert.Equal(["Addons/Packs", "addons/skills", "authoring/tools"], state!.Pages);
	}

	[Fact]
	public async Task Delta_NothingChanged_ReturnsNull()
	{
		var provider = CreateDeltaProvider(State("addons/skills", "authoring/tools"));

		var delta = await provider.CalculateDeltaAsync(State("addons/skills", "authoring/tools"), [], CreateContext());

		Assert.Null(delta);
	}

	[Fact]
	public async Task Delta_NoAnchorState_AnnouncesTheWholeList()
	{
		var provider = CreateDeltaProvider(State("addons/skills", "authoring/tools"));

		var delta = await provider.CalculateDeltaAsync(null, [], CreateContext());

		Assert.NotNull(delta);
		Assert.True(delta!.Appeared);
		Assert.Equal(["addons/skills", "authoring/tools"], delta.Items);
	}

	[Fact]
	public async Task Delta_AddedPage_IsReported()
	{
		var provider = CreateDeltaProvider(State("addons/skills", "authoring/tools"));

		var delta = await provider.CalculateDeltaAsync(State("addons/skills"), [], CreateContext());

		Assert.NotNull(delta);
		Assert.False(delta!.Appeared);
		Assert.Equal(["authoring/tools"], delta.Added);
		Assert.Empty(delta.Removed);
	}

	[Fact]
	public async Task Delta_RemovedPage_IsReported()
	{
		var provider = CreateDeltaProvider(State("addons/skills"));

		var delta = await provider.CalculateDeltaAsync(State("addons/skills", "authoring/tools"), [], CreateContext());

		Assert.NotNull(delta);
		Assert.Equal(["authoring/tools"], delta!.Removed);
		Assert.Empty(delta.Added);
	}

	[Fact]
	public async Task Delta_AppliesExistingDeltasToKnownState()
	{
		var provider = CreateDeltaProvider(State("addons/skills", "authoring/tools"));
		var existing = new HelpPagesSectionDelta { Added = ["authoring/tools"] };

		var delta = await provider.CalculateDeltaAsync(State("addons/skills"), [existing], CreateContext());

		Assert.Null(delta);
	}
}
