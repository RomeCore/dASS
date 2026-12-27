using System.Text.Json.Serialization;
using LiteDB;
using LLMDesktopAssistant.LLM.MVVM.Additional;
using LLMDesktopAssistant.Utils;
using YamlDotNet.Serialization;

namespace LLMDesktopAssistant.LLM.Domain
{
	/// <summary>
	/// Represents the input state of the chat: the text that the user is composing and the data attached to it.
	/// </summary>
	/// <remarks>
	/// The state is a <see cref="ChatObjectBase"/> so its attached data is the same collection and attachment host a
	/// chat message uses. <see cref="Chat.UserInputState"/> holds the persisted draft for a new message, while
	/// <see cref="Chat.EditUserInputState"/> holds the persisted buffer for the message being edited.
	/// </remarks>
	public class UserInputState : ChatObjectBase
	{
		/// <summary>
		/// Gets or sets the login of the user that sends the next message.
		/// </summary>
		public string SenderLogin
		{
			get;
			set => SetProperty(ref field, value);
		} = string.Empty;

		/// <summary>
		/// Gets or sets the text that the user is currently composing.
		/// </summary>
		public string Content
		{
			get;
			set => SetProperty(ref field, value);
		} = string.Empty;

		/// <summary>
		/// Gets or sets the visibility of the next user message.
		/// </summary>
		public MessageVisibility Visibility
		{
			get;
			set => SetProperty(ref field, value);
		} = MessageVisibility.Always;

		private readonly RangeObservableCollection<string> _visibleTo = [];
		/// <summary>
		/// Gets or sets the list of users (logins) or agents (guids) to whom the message is visible.
		/// If empty, it means that the message is visible to all.
		/// </summary>
		public RangeObservableCollection<string> VisibleTo
		{
			get => _visibleTo;
			set => _visibleTo.Reset(value);
		}

		/// <summary>
		/// Gets or sets a value indicating whether a <see cref="VisibleTo"/> is a whitelist filter.
		/// </summary>
		public bool IsVisibleToWhiteList
		{
			get;
			set => SetProperty(ref field, value);
		} = false;

		/// <summary>
		/// Gets or sets a value indicating whether this input may run a slash command. When <see langword="false"/> the content
		/// is inserted verbatim: no token extraction, no execution and no escape removal. Every producer sets it; the
		/// desktop input and the WebUI pass <see langword="true"/> until a participant-rights model exists.
		/// </summary>
		public bool CanExecuteCommand
		{
			get;
			set => SetProperty(ref field, value);
		} = true;

		/// <summary>
		/// Gets a value indicating whether the input state is empty (nothing to send).
		/// </summary>
		[BsonIgnore]
		[JsonIgnore]
		[YamlIgnore]
		public bool IsEmpty => string.IsNullOrWhiteSpace(Content) && AdditionalData.Count == 0;

		/// <summary>
		/// Clears the text and the attached data, disposing the data.
		/// </summary>
		public void Clear()
		{
			Content = string.Empty;
			AdditionalData.Clear();
		}

		/// <summary>
		/// Fills the current state from a message, cloning its restorable parts so the edit buffer owns them.
		/// </summary>
		public void FillFromMessage(UserMessage message)
		{
			SenderLogin = message.SenderLogin;
			Content = message.Content;
			AdditionalData = [.. message.AdditionalData.GetRestorableParts().Select(part => part.Clone())];
			Visibility = message.Visibility;
			VisibleTo = [.. message.VisibleTo];
			IsVisibleToWhiteList = message.IsVisibleToWhiteList;
			CanExecuteCommand = true;
		}

		/// <summary>
		/// Clones the current state to a new instance, cloning the attached data.
		/// </summary>
		public UserInputState Clone()
		{
			return new UserInputState
			{
				SenderLogin = SenderLogin,
				Content = Content,
				AdditionalData = [.. AdditionalData.OfType<AdditionalMessagePart>().Select(part => part.Clone())],
				Visibility = Visibility,
				VisibleTo = VisibleTo,
				IsVisibleToWhiteList = IsVisibleToWhiteList,
				CanExecuteCommand = CanExecuteCommand
			};
		}
	}
}
