using System.Collections.Immutable;
using LiteDB;
using LLMDesktopAssistant.LLM.Domain;

namespace LLMDesktopAssistant.Data.ChatModels
{
	/// <summary>
	/// Represents one persisted chat input state: the text and flags of the draft or of the edit buffer.
	/// </summary>
	/// <remarks>
	/// The attached data is stored as regular <see cref="AdditionalChatDataModel"/> rows under
	/// <see cref="ChatDataParentKind.UserInput"/>, using this row's <see cref="Id"/> as the parent id.
	/// </remarks>
	public class UserInputStateModel
	{
		/// <summary>
		/// Gets or sets the unique identifier of the input state.
		/// </summary>
		[BsonId]
		public int Id { get; set; }

		/// <summary>
		/// Gets or sets the identifier of the chat this input state belongs to.
		/// </summary>
		public int ChatId { get; set; }

		/// <summary>
		/// Gets or sets the role of the row: the new-message draft, the edit buffer or a queued follow-up.
		/// </summary>
		public UserInputStateKind Kind { get; set; }

		/// <summary>
		/// Gets or sets the login of the user that sends the next message.
		/// </summary>
		public string SenderLogin { get; set; } = string.Empty;

		/// <summary>
		/// Gets or sets the text that the user is composing.
		/// </summary>
		public string Content { get; set; } = string.Empty;

		/// <summary>
		/// Gets or sets the visibility of the next user message.
		/// </summary>
		public MessageVisibility Visibility { get; set; } = MessageVisibility.Always;

		/// <summary>
		/// Gets or sets the list of users or agents to whom the message is visible.
		/// </summary>
		public ImmutableList<string> VisibleTo { get; set; } = [];

		/// <summary>
		/// Gets or sets a value indicating whether <see cref="VisibleTo"/> is a whitelist filter.
		/// </summary>
		public bool IsVisibleToWhiteList { get; set; }

		/// <summary>
		/// Gets or sets a value indicating whether the input may run a slash command.
		/// </summary>
		public bool CanExecuteCommand { get; set; } = true;
	}
}
