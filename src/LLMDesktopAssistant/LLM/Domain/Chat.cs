using System.Collections.Specialized;
using LLMDesktopAssistant.Agents.Tasks;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.LLM.Domain
{
	/// <summary>
	/// Represents a chat session.
	/// </summary>
	public class Chat : ChatObjectBase
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="Chat"/> class.
		/// </summary>
		/// <param name="services">The service provider used to resolve dependencies.</param>
		public Chat(IServiceProvider services)
		{
			Services = services;
			Messages.CollectionChanged += OnMessagesChanged;
		}

		/// <summary>
		/// Gets the service provider used to resolve dependencies.
		/// </summary>
		public IServiceProvider Services { get; }

		/// <summary>
		/// The ID of the chat in the database.
		/// </summary>
		public int Id { get; internal set; }

		/// <summary>
		/// The unique session ID for this chat session.
		/// This is temporary, used mostly to separate chats from each other at runtime.
		/// </summary>
		public Guid SessionId { get; } = Guid.NewGuid();

		/// <summary>
		/// Gets or sets the title of the chat session.
		/// </summary>
		public string Title
		{
			get;
			set => SetProperty(ref field, value);
		} = string.Empty;

		/// <summary>
		/// Gets or sets the topic/category of the chat session.
		/// This is a human-readable category like "coding", "roleplay", "dnd", etc.
		/// The color for this topic is generated from its hash for consistent UI display.
		/// </summary>
		public string Topic
		{
			get;
			set => SetProperty(ref field, value);
		} = string.Empty;

		/// <summary>
		/// Gets or sets the sub-topic of the chat session: a narrower label that lives inside the topic
		/// ("programming" -> "hooks, dASS") and colours the second half of the chat's topic marker.
		/// </summary>
		public string SubTopic
		{
			get;
			set => SetProperty(ref field, value);
		} = string.Empty;

		/// <summary>
		/// Gets or sets the value indicating whether the chat session is marked as a favorite.
		/// </summary>
		public bool Favorite
		{
			get;
			set => SetProperty(ref field, value);
		} = false;

		/// <summary>
		/// Gets or sets the value indicating whether the chat session is pinned.
		/// Pinned chats are loaded automatically when the application starts.
		/// </summary>
		public bool Pinned
		{
			get;
			set => SetProperty(ref field, value);
		} = false;

		/// <summary>
		/// The collection of messages in the chat session.
		/// These are managed by <see cref="IChatStorageService"/>.
		/// </summary>
		public RangeObservableCollection<BranchedMessage> Messages { get; } = [];

		/// <summary>
		/// Gets the persisted input state of a new message (draft text, attached data and flags).
		/// Managed by <see cref="IChatStorageService"/>.
		/// </summary>
		public UserInputState UserInputState { get; } = new();

		/// <summary>
		/// Gets the persisted input state of the message being edited (edit buffer).
		/// Managed by <see cref="IChatStorageService"/>.
		/// </summary>
		public UserInputState EditUserInputState { get; } = new();

		/// <summary>
		/// Gets or sets the database ID of the message being edited, or <see langword="null"/> when no message is
		/// being edited.
		/// </summary>
		public int? EditMessageId
		{
			get;
			set => SetProperty(ref field, value);
		} = null;

		/// <summary>
		/// The overall message count associated with chat, including hidden branches's messages.
		/// Just for informational purposes.
		/// </summary>
		public int AllMessageCount
		{
			get;
			internal set => SetProperty(ref field, value);
		} = 0;

		/// <summary>
		/// Gets the collection of agent tasks associated with this chat session.
		/// </summary>
		public RangeObservableCollection<AgentTask> AgentTasks { get; } = [];

		/// <summary>
		/// Gets or sets the injection level the next queued follow-up is composed with.
		/// </summary>
		public FollowUpInjectionLevel FollowUpDefaultLevel
		{
			get;
			set => SetProperty(ref field, value);
		} = FollowUpInjectionLevel.Message;

		/// <summary>
		/// Gets the input state the user is currently working on: the edit buffer while editing, otherwise the
		/// new-message draft.
		/// </summary>
		public UserInputState ActiveUserInputState => FindEditMessage() is not null ? EditUserInputState : UserInputState;

		/// <summary>
		/// Finds the message currently loaded into the edit buffer.
		/// </summary>
		/// <returns>The edited message, or <see langword="null"/> when editing is not active or its message is not in
		/// the visible history.</returns>
		public BranchedMessage? FindEditMessage()
			=> EditMessageId is { } id ? Messages.FirstOrDefault(message => message.MessageId == id) : null;

		/// <summary>
		/// Loads a message into the edit buffer, cloning its restorable parts.
		/// </summary>
		/// <param name="branchedMessage">The message to edit.</param>
		public void BeginEdit(BranchedMessage branchedMessage)
		{
			if (branchedMessage.Message is not UserMessage userMessage)
				throw new ArgumentException("The branched message does not contain a user message.", nameof(branchedMessage));

			EditUserInputState.FillFromMessage(userMessage);
			EditMessageId = branchedMessage.MessageId;
		}

		/// <summary>
		/// Discards the edit buffer and leaves edit mode.
		/// </summary>
		public void EndEdit()
		{
			if (EditMessageId is null && EditUserInputState.IsEmpty)
				return;

			EditMessageId = null;
			EditUserInputState.Clear();
		}

		private void OnMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e)
		{
			if (EditMessageId is not null && FindEditMessage() is null)
				EndEdit();
		}

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
			{
				Messages.CollectionChanged -= OnMessagesChanged;

				foreach (var message in Messages)
				{
					message.Dispose();
				}

				UserInputState.Dispose();
				EditUserInputState.Dispose();
			}
		}
	}
}
