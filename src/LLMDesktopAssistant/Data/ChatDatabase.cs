using LiteDB;
using LLMDesktopAssistant.Data.ChatModels;

namespace LLMDesktopAssistant.Data
{
	/// <summary>
	/// Manages the database for storing and retrieving conversation data.
	/// </summary>
	public class ChatDatabase : IDisposable
	{
		// The memory database is owned by this instance, so two scratch databases are never the same database.
		private readonly MemoryStream? _memory;

		public ILiteDatabase Database { get; }
		public ILiteCollection<ChatModel> Chats { get; }
		public ILiteCollection<MessageNodeModel> MessageNodes { get; }
		public ILiteCollection<MessageModel> Messages { get; }
		public ILiteCollection<ToolCallModel> ToolCalls { get; }
		public ILiteCollection<AdditionalChatDataModel> AdditionalChatData { get; }
		public ILiteCollection<UserInputStateModel> UserInputStates { get; }
		public ILiteCollection<FollowUpMessageModel> FollowUpMessages { get; }

		/// <summary>
		/// Initializes a new instance of the <see cref="ChatDatabase"/> class.
		/// </summary>
		/// <param name="path">The path to the database file, or <see langword="null"/> for a private in-memory database.</param>
		/// <remarks>
		/// A memory database is opened over its own stream, not over <c>Filename=:memory:</c>: LiteDB caches memory
		/// databases by connection string for the whole process, so two scratch databases under that name would be one
		/// database - two scratch chats would write into each other.
		/// </remarks>
		public ChatDatabase(string? path)
		{
			if (path is null)
			{
				_memory = new MemoryStream();
				Database = new LiteDatabase(_memory);
			}
			else
			{
				if (Path.GetDirectoryName(path) is string dir)
					Directory.CreateDirectory(dir);
				Database = new LiteDatabase(path);
			}

			Chats = Database.GetCollection<ChatModel>();
			MessageNodes = Database.GetCollection<MessageNodeModel>();
			Messages = Database.GetCollection<MessageModel>();
			ToolCalls = Database.GetCollection<ToolCallModel>();
			AdditionalChatData = Database.GetCollection<AdditionalChatDataModel>();
			UserInputStates = Database.GetCollection<UserInputStateModel>();
			FollowUpMessages = Database.GetCollection<FollowUpMessageModel>();

			MessageNodes.EnsureIndex(x => x.ChatId);
			MessageNodes.EnsureIndex(x => x.IsRootNode);
			MessageNodes.EnsureIndex(x => x.ParentId);
			MessageNodes.EnsureIndex(x => x.SelectedNodeId);
			ToolCalls.EnsureIndex(x => x.MessageId);
			ToolCalls.EnsureIndex(x => x.ToolCallId);
			AdditionalChatData.EnsureIndex(x => x.ParentKind);
			AdditionalChatData.EnsureIndex(x => x.ParentId);
			UserInputStates.EnsureIndex(x => x.ChatId);
			FollowUpMessages.EnsureIndex(x => x.ChatId);
		}

		/// <summary>
		/// Disposes the database connection.
		/// </summary>
		public void Dispose()
		{
			Database?.Dispose();
			_memory?.Dispose();
		}
	}
}
