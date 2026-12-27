namespace LLMDesktopAssistant.Data.ChatModels
{
	/// <summary>
	/// The role of a persisted <see cref="UserInputStateModel"/> row in its chat.
	/// </summary>
	public enum UserInputStateKind
	{
		/// <summary>
		/// The draft for a new message.
		/// </summary>
		Draft,

		/// <summary>
		/// The buffer of the message being edited.
		/// </summary>
		Edit,

		/// <summary>
		/// One pending follow-up entry of the chat's follow-up queue.
		/// </summary>
		FollowUp
	}
}
