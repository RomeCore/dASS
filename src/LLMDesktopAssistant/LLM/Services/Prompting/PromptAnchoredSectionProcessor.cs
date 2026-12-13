using System.Text;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.Prompting;
using LLMDesktopAssistant.Prompting.Context;

namespace LLMDesktopAssistant.LLM.Services.Prompting
{
	/// <inheritdoc cref="IPromptAnchoredSectionProcessor"/>
	[ChatService(typeof(IPromptAnchoredSectionProcessor))]
	public class PromptAnchoredSectionProcessor(
		Chat chat,
		PromptAnchorLocator anchorLocator,
		IServiceProvider services
	) : IPromptAnchoredSectionProcessor
	{
		/// <inheritdoc/>
		public async Task<PromptStateAnchorMessageData?> ProcessAsync(ChatAgentDescriptor agent,
			EffectiveChatContext effectiveContext, IEnumerable<PromptContextInfo> contexts,
			CancellationToken cancellationToken = default)
		{
			var promptMode = agent.Context.PromptMode;
			if (promptMode != PromptContextMode.Hybrid)
				return null;

			var sections = contexts
				.Where(context => context.Provider is IPromptAnchoredSectionProvider)
				.Select(context => (Addon: context, Provider: (IPromptAnchoredSectionProvider)context.Provider))
				.ToArray();
			var sectionProviders = sections.Select(section => section.Provider).ToArray();

			if (chat.Messages.Count == 0 ||
				chat.Messages[^1].Message is not AssistantMessage { IsCompleted: false } pendingAssistantMessage)
				throw new InvalidOperationException("Expected a pending assistant message, but none was found.");

			// The scan is a pure query shared with the surfaces that only show an anchor: it never writes, so a
			// preview cannot pin one by accident.
			var location = anchorLocator.Locate(agent);
			var anchor = location.Anchor;
			var messageWithAnchor = location.AnchorMessageIndex;

			if (anchor is not null)
			{
				if (messageWithAnchor + 1 < chat.Messages.Count)
				{
					var deltasPerAnchor = new Dictionary<string, List<PromptSectionDeltaBase>>();

					for (int i = messageWithAnchor + 1; i < chat.Messages.Count; i++)
					{
						var branchedMessage = chat.Messages[i];
						if (branchedMessage.Message is AssistantMessage assistantMessage && assistantMessage.SenderAgentId == agent.Id)
						{
							foreach (var deltaData in branchedMessage.Message.AdditionalData.OfType<PromptStateDeltaMessageData>())
							{
								if (deltaData.AnchorId != anchor.Id)
									continue;

								foreach (var delta in deltaData.Sections)
								{
									if (!deltasPerAnchor.TryGetValue(delta.Discriminator, out var deltaList))
										deltasPerAnchor.Add(delta.Discriminator, deltaList = []);
									deltaList.Add(delta);
								}
							}
						}
					}

					var deltas = new List<PromptSectionDeltaBase>();
					var sb = new StringBuilder();

					foreach (var (promptContext, section) in sections)
					{
						var anchorState = anchor.Sections.FirstOrDefault(s => s.Discriminator == section.Discriminator);
						var existingDeltas = deltasPerAnchor.GetValueOrDefault(section.Discriminator) ?? [];

						var execution = new PromptContextExecutionContext
						{
							Chat = effectiveContext.Chat,
							Context = effectiveContext,
							PromptContext = promptContext,
							Services = services
						};
						var newDelta = await PromptContextBudget.RunAsync(execution, token => section.CalculateDeltaAsync(anchorState, existingDeltas, execution, token), cancellationToken);
						if (newDelta is not null)
						{
							newDelta.Discriminator = section.Discriminator;
							deltas.Add(newDelta);
							var rendered = section.RenderDelta(newDelta);
							sb.Append(rendered).Append('\n');
						}
					}

					if (deltas.Count > 0)
					{
						while (sb.Length > 0 && char.IsWhiteSpace(sb[^1]))
							sb.Length--;

						pendingAssistantMessage.AdditionalData.Add(new PromptStateDeltaMessageData
						{
							AnchorId = anchor.Id,
							Sections = [.. deltas],
							Snapshot = sb.ToString()
						});
					}
				}

				return anchor;
			}

			// Rebaseline: create a new anchor on the first raw message after the boundary.
			int targetIndex = location.RebaselineIndex;
			if (targetIndex >= chat.Messages.Count)
				return null;

			var target = chat.Messages[targetIndex];
			var states = await sectionProviders.CaptureStatesAsync(agent, cancellationToken);
			var snapshot = sectionProviders.RenderHeader(states);

			anchor = new PromptStateAnchorMessageData
			{
				Id = GetNextAnchorId(),
				AgentId = agent.Id,
				Sections = [.. states],
				Snapshot = snapshot
			};

			target.Message.AdditionalData.Add(anchor);
			return anchor;
		}

		private int GetNextAnchorId()
		{
			if (!chat.AdditionalData.TryGet<PromptStateAnchorIdCounter>(out var counter))
			{
				counter = new PromptStateAnchorIdCounter();
				chat.AdditionalData.TryReplace(counter);
			}

			counter.LastId++;
			return counter.LastId;
		}
	}
}
