namespace LLMDesktopAssistant.LLM.Domain
{
	public static class AssistantMessageStatusExtensions
	{
		/// <summary>
		/// Determines if the given message status is a terminal state, meaning it is finished.
		/// </summary>
		/// <param name="status">The message status to check.</param>
		/// <returns>True if the status is terminal, otherwise false.</returns>
		public static bool IsTerminal(this AssistantMessageStatus status)
		{
			return status is AssistantMessageStatus.Interrupted or AssistantMessageStatus.Success or
				AssistantMessageStatus.Error or AssistantMessageStatus.Cancelled;
		}
	}
}