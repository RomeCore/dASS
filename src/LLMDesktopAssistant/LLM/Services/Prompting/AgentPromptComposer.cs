using System.Text;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.Prompting;
using LLMDesktopAssistant.Prompting.Context;
using LLMDesktopAssistant.Prompting.Context.Notifications;
using LLMDesktopAssistant.Prompting.Hooks;
using LLMDesktopAssistant.Tools.Execution.Support;
using RCLargeLanguageModels.Messages;
using RCLargeLanguageModels.Tools;

namespace LLMDesktopAssistant.LLM.Services.Prompting
{
	/// <inheritdoc cref="IAgentPromptComposer"/>
	[ChatService(typeof(IAgentPromptComposer))]
	public class AgentPromptComposer(
		Chat chat,
		IChatSettingsService chatSettings,
		IChatMessageQuoteRenderer messageQuoteRenderer,
		IAgentEffectiveMessagesProvider effectiveMessagesProvider,
		IEnumerable<IPromptBuildingHook> promptBuildingHooks,
		IPromptAnchoredSectionProcessor promptAnchoredSectionProcessor,
		IPromptNotificationProcessor promptNotificationProcessor,
		IPromptSupersedeContextProcessor promptSupersedeContextProcessor,
		IAddonSetCollector<PromptContextInfo> promptContextCollector,
		IPromptDumpService promptDumpService,
		IServiceProvider services
		) : IAgentPromptComposer
	{
		private const string summaryTag = "summary";
		private const string notificationTag = "notification";
		private const string systemReminderTag = "system-reminder";

		/// <inheritdoc/>
		public async Task<AgentPromptBundle> BuildAsync(ChatAgentDescriptor agent,
			CancellationToken cancellationToken = default)
		{
			var effectiveContext = effectiveMessagesProvider.GetEffectiveMessages(agent);

			var hooks = promptBuildingHooks.OrderBy(h => h.Order).ToList();

			List<IMessage> result = [];
			var disabledCheckpoints = agent.Context.GetEffectiveDisabledFlags(chatSettings.Settings);

			var promptContextInfos = promptContextCollector.GetAddonsForAgent(agent);
			var promptContextProviders = promptContextInfos.Select(i => i.Provider).ToArray();

			var promptMode = agent.Context.PromptMode;
			var anchor = await promptAnchoredSectionProcessor.ProcessAsync(agent, effectiveContext,
				promptContextInfos, cancellationToken);
			promptNotificationProcessor.Process(agent, effectiveContext);
			await promptSupersedeContextProcessor.ProcessAsync(agent, effectiveContext,
				promptContextInfos, cancellationToken);

			SystemPromptSnapshot header;
			string headerSource;
			switch (promptMode)
			{
				case PromptContextMode.Static:
					var settings = agent.Context;
					if (settings.Snapshot is null)
					{
						settings.Snapshot = await promptContextProviders.Anchored()
							.RenderHeaderAsync(agent, cancellationToken);
					}

					header = settings.Snapshot;
					headerSource = "static";
					break;

				case PromptContextMode.Hybrid when anchor != null:
					header = anchor.Snapshot;
					headerSource = $"anchor#{anchor.Id}";
					break;

				default:
					header = await promptContextProviders.Anchored().RenderHeaderAsync(agent, cancellationToken);
					headerSource = "live";
					break;
			}

			var summaryCheckpoint = effectiveContext.Checkpoints.LastOrDefault(c =>
				(c.Checkpoint.Kind & ~disabledCheckpoints).HasFlag(ContextCheckpointKind.Summary));

			result.Add(new SystemMessage(header.Text));
			if (summaryCheckpoint != null)
				result.Add(new RCLargeLanguageModels.Messages.UserMessage(Senders.User, $"""
					<{summaryTag}>
					{summaryCheckpoint.Checkpoint.Context}
					</{summaryTag}>
					"""));

			// SCM stamps: walk up beyond effective message history (but including one effective message)
			// to find the most recent stamp of each type.
			Dictionary<string, (int MsgId, int Order, PromptSupersedeStampBase Stamp)>? seenStamps = [];
			int indexOfFirstSenderMessage = effectiveContext.EffectiveMessagesStartIndex;
			for (int i = 0; i < effectiveContext.Messages.Count; i++)
			{
				var branchedMessage = effectiveContext.Messages[i].BranchedMessage;
				if (branchedMessage.Message is Domain.AssistantMessage assistantMessage && assistantMessage.SenderAgentId == agent.Id)
				{
					indexOfFirstSenderMessage = branchedMessage.MessageIndex;
					break;
				}
			}

			// Clamp the start: an empty chat reports a start index of 0 with no messages behind it.
			for (int i = Math.Min(indexOfFirstSenderMessage, chat.Messages.Count - 1); i >= 0; i--)
			{
				var branchedMessage = chat.Messages[i];

				if (branchedMessage.Message is not Domain.AssistantMessage assistantMessage || assistantMessage.SenderAgentId != agent.Id)
					continue;
				if (assistantMessage.AdditionalData.TryGet<PromptSupersedeStampMessageData>() is not { } stampData)
					continue;

				foreach (var stamp in stampData.Stamps)
				{
					if (seenStamps.ContainsKey(stamp.Discriminator))
						continue;

					seenStamps[stamp.Discriminator] = (i, seenStamps.Count, stamp);
				}
			}

			// SCM announcements (anchor deltas and supersede stamps) carried by messages hidden from the agent
			// must still reach it: collect them from the raw history and render them at the nearest visible
			// assistant message. When nothing is hidden the map is empty and the loop below is unchanged.
			var hiddenAnnouncements = anchor is null
				? null
				: CollectHiddenAnnouncements(chat.Messages, effectiveContext, agent.Id, anchor,
					effectiveContext.EffectiveMessagesStartIndex);

			for (int i = 0; i < effectiveContext.Messages.Count; i++)
			{
				var effectiveMessage = effectiveContext.Messages[i];
				var branchedMessage = effectiveMessage.BranchedMessage;

				IEnumerable<IMessage> messages;
				bool isPendingAssistant = false;
				if (branchedMessage.Message is Domain.AssistantMessage _assistantMessage && !_assistantMessage.IsCompleted)
				{
					isPendingAssistant = true;
					messages = [];
				}
				else
				{
					messages = ConvertMessageForAgent(effectiveMessage, agent);
				}

				foreach (var hook in hooks)
				{
					var editedMessages = hook.ModifyFinalContext(messages, branchedMessage, agent);
					if (editedMessages != null)
						messages = editedMessages;
				}

				if (branchedMessage.Message is Domain.AssistantMessage assistantMessage
					&& assistantMessage.SenderAgentId == agent.Id)
				{
					var scmAppendixSb = new StringBuilder();
					scmAppendixSb.Append($"<{systemReminderTag}>").Append('\n');
					int dataCounter = 0;

					// Process SCM announcements carried by hidden messages (rendered at this message).
					if (hiddenAnnouncements is not null && hiddenAnnouncements.TryGetValue(i, out var hiddenSnapshots))
					{
						foreach (var snapshot in hiddenSnapshots)
						{
							scmAppendixSb.Append(snapshot).Append('\n');
							dataCounter++;
						}
					}

					// Process SCM anchor deltas.
					if (anchor is not null && branchedMessage.Message.AdditionalData
						.TryGet<PromptStateDeltaMessageData>() is { } deltas)
					{
						if (deltas.AnchorId == anchor.Id && !string.IsNullOrWhiteSpace(deltas.Snapshot))
						{
							scmAppendixSb.Append(deltas.Snapshot).Append('\n');
							dataCounter++;
						}
					}

					// Process SCM supersede stamps.
					if (seenStamps != null)
					{
						// Render stamps if the message is the first message after cut.
						// This should include the stamps before the cut.
						foreach (var (_, _, stamp) in seenStamps.Values
							.OrderBy(s => s.MsgId)
							.ThenBy(s => s.Order))
						{
							if (!string.IsNullOrWhiteSpace(stamp.Snapshot))
							{
								scmAppendixSb.Append(stamp.Snapshot).Append('\n');
								dataCounter++;
							}
						}
						seenStamps = null;
					}
					else if (branchedMessage.Message.AdditionalData.TryGet<PromptSupersedeStampMessageData>() is { } stamps)
					{
						foreach (var stamp in stamps.Stamps)
						{
							if (!string.IsNullOrWhiteSpace(stamp.Snapshot))
							{
								scmAppendixSb.Append(stamp.Snapshot).Append('\n');
								dataCounter++;
							}
						}
					}

					// Process SCM live tails.
					if (isPendingAssistant)
					{
						var liveContexts = promptContextInfos.Where(i => i.Provider is IPromptLiveTailContextProvider).ToArray();
						if (liveContexts.Length > 0)
						{
							var sb = new StringBuilder();
							foreach (var promptContext in liveContexts)
							{
								var liveProvider = (IPromptLiveTailContextProvider)promptContext.Provider;
								var liveExecution = new PromptContextExecutionContext
								{
									Chat = effectiveContext.Chat,
									Context = effectiveContext,
									PromptContext = promptContext,
									Services = services
								};
								var liveContext = await PromptContextBudget.RunAsync(liveExecution, token => liveProvider.ProvideAsync(liveExecution, token), cancellationToken);
								if (!string.IsNullOrWhiteSpace(liveContext))
								{
									scmAppendixSb.Append(liveContext).Append('\n');
									dataCounter++;
								}
							}
						}
					}

					if (dataCounter == 0)
						scmAppendixSb.Clear();
					else
						scmAppendixSb.Append($"</{systemReminderTag}>");

					// Process SCM notifications.
					if (branchedMessage.Message.AdditionalData.TryGet<PromptNotificationMessageData>() is { } notifications
						&& !string.IsNullOrWhiteSpace(notifications.Snapshot))
					{
						if (dataCounter > 0)
							scmAppendixSb.Append('\n');

						scmAppendixSb.Append($"<{notificationTag}>").Append('\n');
						scmAppendixSb.Append(notifications.Snapshot).Append('\n');
						scmAppendixSb.Append($"</{notificationTag}>");
						dataCounter++;
					}

					if (dataCounter > 0)
					{
						if (result.Count > 0 && result[^1] is IToolMessage lastToolMessage)
						{
							// Replace the last tool result with the new one, appending the system reminder.
							// This helps to avoid interrupting the assistant's tool cycle.
							var lastToolResult = lastToolMessage.Result;
							var replacedToolResult = new RCLargeLanguageModels.Tools.ToolResult(lastToolResult.Status,
								$"""
								{lastToolResult.Content}
								{scmAppendixSb}
								""", lastToolResult.Attachments);
							result[^1] = new RCLargeLanguageModels.Messages.ToolMessage(replacedToolResult,
								lastToolMessage.ToolCallId, lastToolMessage.ToolName);
						}
						else
						{
							result.Add(new RCLargeLanguageModels.Messages.UserMessage(scmAppendixSb.ToString()));
						}
					}
				}

				result.AddRange(messages);
			}

			List<FunctionTool> tools = [.. header.Tools.Select(t => t.ToFunctionTool())];

			if (PromptDumpService.IsEnabled)
				promptDumpService.Dump(result, tools, $"mode={promptMode}; header={headerSource}");

			return new AgentPromptBundle(result, tools);
		}

		private List<IMessage> ConvertMessageForAgent(EffectiveMessage effectiveMessage,
			ChatAgentDescriptor agent)
		{
			var branchedMessage = effectiveMessage.BranchedMessage;
			var affectedCheckpoints = effectiveMessage.AffectedCheckpoints;
			var message = branchedMessage.Message;

			if (message is Domain.AssistantMessage assistantMessage && assistantMessage.SenderAgentId == agent.Id)
			{
				List<IToolCall> toolCalls = [];
				List<IMessage> messages = [];

				foreach (var toolCall in assistantMessage.ToolCalls)
				{
					toolCalls.Add(new FunctionToolCall(toolCall.ToolCallId, toolCall.ToolName, toolCall.Arguments ?? string.Empty));
					var status = ConvertToolStatus(toolCall.Status);
					bool toolCompacted = affectedCheckpoints.HasFlag(ContextCheckpointKind.ForcedToolCompaction)
						|| (toolCall.CanBeCompacted && affectedCheckpoints.HasFlag(ContextCheckpointKind.ToolCompaction));
					var resultContent = toolCompacted
						? GetCompactedToolResultContent(toolCall.Status)
						: AppendContentParts(toolCall);
					var toolResult = new ToolResult(status, resultContent,
						toolCompacted ? [] : toolCall.GetNativeAttachments());
					messages.Add(new ToolMessage(toolResult, toolCall.ToolCallId, toolCall.ToolName));
				}

				bool reasoningCompacted = affectedCheckpoints.HasFlag(ContextCheckpointKind.ReasoningCompaction);
				var result = new RCLargeLanguageModels.Messages.AssistantMessage(
					assistantMessage.Content ?? string.Empty,
					reasoningCompacted ? string.Empty : assistantMessage.ReasoningContent ?? string.Empty,
					toolCalls: toolCalls,
					attachments: assistantMessage.GetNativeAttachments());
				messages.Insert(0, result);

				return messages;
			}

			var renderedQuote = messageQuoteRenderer.Render(branchedMessage,
				effectiveMessage.Facets, effectiveMessage.Identity, effectiveMessage.AffectedCheckpoints);
			return [new RCLargeLanguageModels.Messages.UserMessage(Senders.User,
				renderedQuote.Content, renderedQuote.NativeAttachments)];
		}

		/// <summary>
		/// Appends the text a tool wrote onto the call (user consent notes and any other content part) to
		/// the call's result content. Compacted calls are replaced by their marker and contribute no text.
		/// </summary>
		private static string AppendContentParts(Domain.ToolCall toolCall) =>
			ToolCallContentBuilder.Build(toolCall.ResultContent, toolCall.AdditionalData, toolCall.ModelFacingNotes);

		private static ToolResultStatus ConvertToolStatus(ToolStatus status) => status switch
		{
			ToolStatus.None => ToolResultStatus.NoResult,
			ToolStatus.WaitingForApproval => ToolResultStatus.NoResult,
			ToolStatus.Executing => ToolResultStatus.NoResult,
			ToolStatus.Success => ToolResultStatus.Success,
			ToolStatus.Error => ToolResultStatus.Error,
			// The model-facing vocabulary has no "refused" member, and the rejection reason travels as the
			// result text; the failure status is the closest thing the prompt can say.
			ToolStatus.Rejected => ToolResultStatus.Error,
			ToolStatus.Cancelled => ToolResultStatus.Cancelled,
			_ => ToolResultStatus.NoResult
		};

		private static string GetCompactedToolResultContent(ToolStatus status) => status switch
		{
			ToolStatus.Success => "[TOOL RESULT WAS COMPACTED, SUCCESSFUL BEFORE]",
			ToolStatus.Error => "[TOOL RESULT WAS COMPACTED, FAULTED BEFORE]",
			ToolStatus.Rejected => "[TOOL RESULT WAS COMPACTED, REJECTED BEFORE]",
			ToolStatus.Cancelled => "[TOOL RESULT WAS COMPACTED, CANCELLED BEFORE]",
			_ => "[TOOL RESULT WAS COMPACTED]"
		};

		/// <summary>
		/// Collects the SCM announcements (anchor deltas and supersede stamps) carried by messages that are
		/// <em>not</em> in the agent's effective set, keyed by the effective index of the assistant message that
		/// should host them: the nearest visible assistant message at or after the carrier, or the pending turn
		/// when there is none. A message hidden from the agent must not silence the state changes it announced.
		/// </summary>
		internal static Dictionary<int, List<string>> CollectHiddenAnnouncements(
			IReadOnlyList<BranchedMessage> rawMessages,
			EffectiveChatContext effectiveContext,
			Guid agentId,
			PromptStateAnchorMessageData anchor,
			int effectiveStartIndex)
		{
			var visible = new HashSet<BranchedMessage>();
			var assistantHosts = new List<(int RawIndex, int EffectiveIndex)>();

			for (int i = 0; i < effectiveContext.Messages.Count; i++)
			{
				var effectiveMessage = effectiveContext.Messages[i];
				visible.Add(effectiveMessage.BranchedMessage);

				if (effectiveMessage.BranchedMessage.Message is Domain.AssistantMessage)
					assistantHosts.Add((effectiveMessage.BranchedMessage.MessageIndex, i));
			}

			var result = new Dictionary<int, List<string>>();

			for (int r = Math.Max(0, effectiveStartIndex); r < rawMessages.Count; r++)
			{
				var branchedMessage = rawMessages[r];

				if (visible.Contains(branchedMessage))
					continue;
				if (branchedMessage.Message is not Domain.AssistantMessage assistant || assistant.SenderAgentId != agentId)
					continue;

				List<string>? snapshots = null;

				if (assistant.AdditionalData.TryGet<PromptStateDeltaMessageData>(out var deltas)
					&& deltas.AnchorId == anchor.Id
					&& !string.IsNullOrWhiteSpace(deltas.Snapshot))
					(snapshots ??= []).Add(deltas.Snapshot);

				if (assistant.AdditionalData.TryGet<PromptNotificationMessageData>(out var notifications))
					(snapshots ??= []).Add(notifications.Snapshot);

				if (assistant.AdditionalData.TryGet<PromptSupersedeStampMessageData>(out var stamps))
					foreach (var stamp in stamps.Stamps)
						(snapshots ??= []).Add(stamp.Snapshot);

				if (snapshots is null)
					continue;

				var host = assistantHosts.Count == 0 ? effectiveContext.Messages.Count - 1 : assistantHosts[^1].EffectiveIndex;
				foreach (var (rawIndex, effectiveIndex) in assistantHosts)
				{
					if (rawIndex >= branchedMessage.MessageIndex)
					{
						host = effectiveIndex;
						break;
					}
				}

				if (!result.TryGetValue(host, out var list))
					result[host] = list = [];

				list.AddRange(snapshots);
			}

			return result;
		}
	}
}
