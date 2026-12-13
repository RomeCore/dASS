using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Prompting;
using LLMDesktopAssistant.Prompting.Context;
using LLMDesktopAssistant.Prompting.Context.AddonItems;
using LLMDesktopAssistant.Prompting.Context.Providers.Tools;
using LLMDesktopAssistant.Prompting.Context.Scripting;
using LLMDesktopAssistant.Prompting.Footprints;
using LLMDesktopAssistant.Utils.Language;
using RCLargeLanguageModels.Tools;
using Serilog;

namespace LLMDesktopAssistant.LLM.Services.Prompting
{
	/// <summary>
	/// Prices the system prompt of one agent: the text, a row per section, the summary block and the tools.
	/// </summary>
	/// <remarks>
	/// The report is an estimate and says so; the measured usage a turn records stays the only authoritative figure.
	/// The service exists because two surfaces ask the same question - the settings preview and the anchor dialog -
	/// and the answer depends on the prompt mode, the effective messages and the anchor scan, none of which a view
	/// model should own. It never writes: the anchor scan is a pure query and the capture of a section is not
	/// expected to mutate the chat.
	/// </remarks>
	[ChatService(typeof(PromptAuditService))]
	public class PromptAuditService(
		IChatSettingsService chatSettings,
		IAgentEffectiveMessagesProvider effectiveMessagesProvider,
		IAddonSetCollector<PromptContextInfo> promptContextCollector,
		PromptAnchorLocator anchorLocator,
		AddonFragments fragments)
	{
		/// <summary>
		/// The discriminator of the row that stands for the summary checkpoint block.
		/// </summary>
		public const string SummaryRowDiscriminator = "summary";

		/// <summary>
		/// The discriminator of the single row of a frozen static snapshot.
		/// </summary>
		public const string StaticRowDiscriminator = "static";

		private static readonly PromptSectionFootprint EmptyFootprint = new(0, 0, 0, 0);

		/// <summary>
		/// Builds the audit of the given agent's prompt.
		/// </summary>
		/// <param name="agent">The agent whose prompt is priced.</param>
		/// <param name="cancellationToken">The caller's token - a newer preview request cancels the older one.</param>
		/// <returns>The report the surfaces show.</returns>
		public async Task<PromptAuditReport> BuildAsync(ChatAgentDescriptor agent,
			CancellationToken cancellationToken = default)
		{
			var contexts = promptContextCollector.GetAddonsForAgent(agent).ToArray();
			var effectiveContext = effectiveMessagesProvider.GetEffectiveMessages(agent);
			var summaryText = GetSummaryText(agent, effectiveContext);
			var summaryTokens = summaryText is null ? 0 : HeuristicTokenizer.Estimate(summaryText);

			switch (agent.Context.PromptMode)
			{
				case PromptContextMode.Static:
					return BuildStatic(agent, summaryTokens);

				case PromptContextMode.Hybrid:
					var location = anchorLocator.Locate(agent);
					if (location.Anchor is { } anchor)
						return BuildFromAnchor(anchor, contexts, summaryTokens);

					return await BuildLiveAsync(contexts, agent, summaryTokens, cancellationToken) with
					{
						Status = PromptAuditStatus.AnchorPending
					};

				default:
					return await BuildLiveAsync(contexts, agent, summaryTokens, cancellationToken);
			}
		}

		/// <summary>
		/// Prices one stored anchor, for the message that carries it.
		/// </summary>
		/// <param name="agent">The agent the anchor belongs to, or <see langword="null"/> when it no longer exists.</param>
		/// <param name="anchor">The anchor to price.</param>
		/// <returns>The report of the frozen text, with the stored states re-rendered by current code.</returns>
		/// <remarks>
		/// Without the agent there are no sections to re-render, so the rows are empty and the frozen text is all the
		/// dialog has.
		/// </remarks>
		public PromptAuditReport BuildForAnchor(ChatAgentDescriptor? agent, PromptStateAnchorMessageData anchor)
		{
			if (agent is null)
				return BuildFromAnchor(anchor, [], 0);

			var contexts = promptContextCollector.GetAddonsForAgent(agent).ToArray();
			var summaryText = GetSummaryText(agent, effectiveMessagesProvider.GetEffectiveMessages(agent));
			var summaryTokens = summaryText is null ? 0 : HeuristicTokenizer.Estimate(summaryText);

			return BuildFromAnchor(anchor, contexts, summaryTokens);
		}

		/// <summary>
		/// Renders the summary checkpoint block the composer would send, or <see langword="null"/> when none is in force.
		/// </summary>
		/// <remarks>
		/// The block is a message of its own, so it never enters the header text; it is estimated here so that the
		/// report's total can include it.
		/// </remarks>
		private string? GetSummaryText(ChatAgentDescriptor agent, EffectiveChatContext effectiveContext)
		{
			var disabledCheckpoints = agent.Context.GetEffectiveDisabledFlags(chatSettings.Settings);
			var summary = effectiveContext.Checkpoints.LastOrDefault(checkpoint =>
				(checkpoint.Checkpoint.Kind & ~disabledCheckpoints).HasFlag(ContextCheckpointKind.Summary));

			return summary is null ? null : PromptSummaryBlock.Format(summary.Checkpoint.Context ?? string.Empty);
		}

		/// <summary>
		/// Builds the report of a frozen static snapshot: the text is the snapshot, and the table has one row because
		/// a snapshot keeps no section states to split.
		/// </summary>
		private PromptAuditReport BuildStatic(ChatAgentDescriptor agent, int summaryTokens)
		{
			var snapshot = agent.Context.Snapshot;
			if (snapshot is null)
			{
				return new PromptAuditReport
				{
					Status = PromptAuditStatus.SnapshotMissing,
					Text = string.Empty,
					Rows = [],
					Total = summaryTokens
				};
			}

			var textTokens = HeuristicTokenizer.Estimate(snapshot.Text);
			var toolsTokens = snapshot.Tools.Sum(tool => HeuristicTokenizer.Estimate(fragments.RenderTool(new ToolItem
			{
				Name = tool.Name,
				Description = tool.Description,
				ArgumentSchema = tool.ArgumentSchema
			})));

			return new PromptAuditReport
			{
				Status = PromptAuditStatus.Static,
				Text = snapshot.Text,
				Rows =
				[
					new PromptAuditRow(StaticRowDiscriminator, Locale.GetKey("prompt.audit.section.static"),
						new PromptSectionFootprint(textTokens + toolsTokens, toolsTokens, 0, textTokens)),
					.. SummaryRow(summaryTokens)
				],
				Total = textTokens + toolsTokens + summaryTokens
			};
		}

		/// <summary>
		/// Builds the report of a live capture: every section is captured now and priced on its own.
		/// </summary>
		private static async Task<PromptAuditReport> BuildLiveAsync(PromptContextInfo[] contexts,
			ChatAgentDescriptor agent, int summaryTokens, CancellationToken cancellationToken)
		{
			List<PromptAuditRow> rows = [];
			List<SystemPromptSnapshot> rendered = [];

			foreach (var context in contexts)
			{
				if (context.Provider is not IPromptAnchoredSectionProvider section)
					continue;

				var state = await CaptureAsync(context, section, agent, cancellationToken);
				if (state is null)
				{
					rows.Add(new PromptAuditRow(section.Discriminator, context.NameKey, EmptyFootprint, Failed: true));
					continue;
				}

				var snapshot = section.RenderState(state);
				rendered.Add(snapshot);
				rows.Add(new PromptAuditRow(section.Discriminator, context.NameKey,
					Account(section, state, snapshot.Text)));
			}

			var header = PromptSectionExtensions.MergeHeader(rendered);
			rows.AddRange(SummaryRow(summaryTokens));

			return new PromptAuditReport
			{
				Status = PromptAuditStatus.Live,
				Text = header.Text,
				Rows = [.. rows],
				Total = rows.Sum(row => row.Footprint.Total)
			};
		}

		/// <summary>
		/// Builds the report of a stored anchor: the text and the total are the frozen bytes - what was really sent -
		/// and the rows are the stored states rendered by current code.
		/// </summary>
		/// <remarks>
		/// The rows are a re-render, so they describe today's sections rather than the frozen text: once any addon or
		/// template changed, the two differ by design. Nothing is announced about that, because an anchor is historical
		/// by definition and the difference is the normal state of an old anchor, not a defect.
		/// </remarks>
		private static PromptAuditReport BuildFromAnchor(PromptStateAnchorMessageData anchor,
			PromptContextInfo[] contexts, int summaryTokens)
		{
			List<PromptAuditRow> rows = [];

			foreach (var context in contexts)
			{
				if (context.Provider is not IPromptAnchoredSectionProvider section)
					continue;

				var state = anchor.Sections.FirstOrDefault(stored => stored.Discriminator == section.Discriminator);
				if (state is null)
					continue;

				rows.Add(new PromptAuditRow(section.Discriminator, context.NameKey,
					Account(section, state, section.RenderState(state).Text)));
			}

			rows.AddRange(SummaryRow(summaryTokens));

			return new PromptAuditReport
			{
				Status = PromptAuditStatus.Anchor,
				Text = anchor.Snapshot.Text,
				Rows = [.. rows],
				Total = rows.Sum(row => row.Footprint.Total)
			};
		}

		/// <summary>
		/// Captures one section under its own timeout, turning a hang or a failure into an absent section.
		/// </summary>
		private static async Task<PromptSectionStateBase?> CaptureAsync(PromptContextInfo context,
			IPromptAnchoredSectionProvider section, ChatAgentDescriptor agent, CancellationToken cancellationToken)
		{
			using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeout.CancelAfter(Math.Clamp(context.TimeoutMs, 1, ScriptPromptContextHelper.MaxTimeoutMs));

			try
			{
				return await section.CaptureStateAsync(agent, timeout.Token);
			}
			catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
			{
				Log.Warning("Prompt section '{Section}' did not capture within {Timeout} ms; the audit shows it as absent.",
					context.Name, context.TimeoutMs);
				return null;
			}
			catch (Exception ex)
			{
				Log.Warning(ex, "Prompt section '{Section}' failed to capture; the audit shows it as absent.",
					context.Name);
				return null;
			}
		}

		/// <summary>
		/// Prices one captured state through the section itself, falling back to "all text is scaffolding".
		/// </summary>
		private static PromptSectionFootprint Account(IPromptAnchoredSectionProvider section,
			PromptSectionStateBase state, string sectionText) =>
			section is IPromptSectionAccountant accountant
				? accountant.Account(state)
				: PromptSectionFootprint.OfText(sectionText);

		/// <summary>
		/// Builds the row of the summary block, or nothing when there is no block.
		/// </summary>
		private static ImmutableList<PromptAuditRow> SummaryRow(int summaryTokens) =>
			summaryTokens == 0
				? []
				: [new PromptAuditRow(SummaryRowDiscriminator, Locale.GetKey("prompt.audit.section.summary"),
					new PromptSectionFootprint(summaryTokens, 0, 0, summaryTokens))];
	}
}
