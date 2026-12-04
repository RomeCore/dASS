namespace LLMDesktopAssistant.LLM.Domain
{
	/// <summary>
	/// Represents the status of an assistant message.
	/// </summary>
	public enum AssistantMessageStatus
	{
		/// <summary>
		/// The message is pending and has not been processed yet.
		/// </summary>
		Pending,

		/// <summary>
		/// The message is being streamed and will be updated as it progresses.
		/// </summary>
		Streaming,

		/// <summary>
		/// Chat has been closed when message has been streaming/executing.
		/// </summary>
		Interrupted,

		/// <summary>
		/// The message has been successfully processed.
		/// </summary>
		Success,

		/// <summary>
		/// The message processing failed.
		/// </summary>
		Error,

		/// <summary>
		/// The message was cancelled by the user.
		/// </summary>
		Cancelled
	}
}