using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.Prompting;
using LLMDesktopAssistant.Prompting.Context;

namespace LLMDesktopAssistant.LLM.Services.Prompting
{
	/// <summary>
	/// Where the anchor of an agent stands in the raw chat history, and where a new one would have to be pinned.
	/// </summary>
	/// <param name="BoundaryIndex">The index of the newest enabled checkpoint in the raw history, or -1 for none.</param>
	/// <param name="Anchor">The anchor the next request would reuse, or <see langword="null"/> when there is none.</param>
	/// <param name="AnchorMessageIndex">The index of the raw message carrying <paramref name="Anchor"/>, or -1.</param>
	public sealed record PromptAnchorLocation(int BoundaryIndex, PromptStateAnchorMessageData? Anchor,
		int AnchorMessageIndex)
	{
		/// <summary>
		/// Gets the index of the first raw message after the boundary: the message a rebaseline anchor lands on.
		/// </summary>
		public int RebaselineIndex => BoundaryIndex + 1;
	}

	/// <summary>
	/// Finds the anchor an agent would reuse, without touching the chat.
	/// </summary>
	/// <remarks>
	/// The scan is a pure query, shared by the processor that creates anchors and by the surfaces that only want to
	/// show one (the prompt preview, the anchor dialog). A settings page must never pin an anchor or calculate a
	/// delta, so it cannot go through the processor; a second copy of the rules would drift from this one.
	/// </remarks>
	[ChatService(typeof(PromptAnchorLocator))]
	public class PromptAnchorLocator(Chat chat, IChatSettingsService chatSettings)
	{
		/// <summary>
		/// Locates the anchor of the given agent.
		/// </summary>
		/// <param name="agent">The agent whose anchor is wanted.</param>
		/// <returns>The boundary, the anchor and the message it sits on.</returns>
		/// <remarks>
		/// The boundary is the newest enabled checkpoint, located in the raw history: an anchor must survive its own
		/// message being hidden from agents, so the visibility-filtered effective set cannot be used.
		/// </remarks>
		public PromptAnchorLocation Locate(ChatAgentDescriptor agent)
		{
			var disabledCheckpoints = agent.Context.GetEffectiveDisabledFlags(chatSettings.Settings);

			int boundaryIndex = -1;
			for (int i = chat.Messages.Count - 1; i >= 0; i--)
			{
				if (chat.Messages[i].Message.AdditionalData.TryGet<ContextCheckpoint>(out var checkpoint)
					&& checkpoint.IsCompletedAndEnabled
					&& (checkpoint.Kind & ~disabledCheckpoints) != ContextCheckpointKind.None)
				{
					boundaryIndex = i;
					break;
				}
			}

			// Walking the raw history from the newest message down keeps an anchor carried by a hidden message
			// reachable, and stopping at the first hit is what makes it the newest one: a boundary that moved
			// backwards can leave several anchors above it, and only the newest encodes the newer state.
			for (int i = chat.Messages.Count - 1; i > boundaryIndex; i--)
			{
				foreach (var candidate in chat.Messages[i].Message.AdditionalData.GetAll<PromptStateAnchorMessageData>())
				{
					if (candidate.AgentId != agent.Id)
						continue;

					return new PromptAnchorLocation(boundaryIndex, candidate, i);
				}
			}

			return new PromptAnchorLocation(boundaryIndex, null, -1);
		}
	}
}
