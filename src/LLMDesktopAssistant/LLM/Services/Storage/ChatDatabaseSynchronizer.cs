using System.ComponentModel;
using LLMDesktopAssistant.Data;
using LLMDesktopAssistant.Data.ChatModels;
using LLMDesktopAssistant.LLM.Domain;

namespace LLMDesktopAssistant.LLM.Services.Storage
{
	/// <summary>
	/// Synchronizes the chat itself (domain object) with its <see cref="ChatModel"/> row: title, topic,
	/// settings profile and the edit target id. The input states live in their own synchronizers.
	/// Owned by <see cref="IChatStorageService"/>, created once per chat scope.
	/// </summary>
	public class ChatDatabaseSynchronizer : Disposable
	{
		private readonly ChatDatabase _database;
		private readonly IChatSettingsService _chatSettings;
		private readonly AdditionalChatDataCollectionSynchronizer _additionalDataSynchronizer;
		private UserInputStateDatabaseSynchronizer _userInputSynchronizer;
		private UserInputStateDatabaseSynchronizer _editUserInputSynchronizer;

		/// <summary>
		/// The chat domain object being synchronized.
		/// </summary>
		public Chat Target { get; }

		/// <summary>
		/// The database model of the chat.
		/// </summary>
		public ChatModel Model { get; }

		/// <summary>
		/// Loads (or creates when missing) the chat model, applies its values to the domain object
		/// and subscribes to all changes.
		/// </summary>
		public ChatDatabaseSynchronizer(ChatDatabase database, Chat target,
			IChatSettingsService chatSettings, IServiceProvider services)
		{
			_database = database;
			Target = target;
			_chatSettings = chatSettings;

			var model = database.Chats.FindById(target.Id);
			if (model == null)
			{
				// The chat is not stored yet (e.g. an in-memory chat): create the row.
				model = new ChatModel
				{
					Id = target.Id,
					Title = target.Title,
					Topic = target.Topic,
					SubTopic = target.SubTopic,
					Favorite = target.Favorite,
					Pinned = target.Pinned,
					RootNodeId = -1,
					LeafNodeId = -1,
					SettingsProfile = chatSettings.Settings.Id,
					CreatedAt = target.CreatedAt == DateTime.MinValue ? DateTime.Now : target.CreatedAt,
					LastModifiedAt = DateTime.Now
				};
				database.Chats.Insert(model);
				target.Id = model.Id;
			}
			else
			{
				// Load stored values into the domain.
				target.Title = model.Title;
				target.Topic = model.Topic;
				target.SubTopic = model.SubTopic;
				target.Favorite = model.Favorite;
				target.Pinned = model.Pinned;
				target.AllMessageCount = database.MessageNodes.Count(m => m.ChatId == target.Id);
				target.FollowUpDefaultLevel = model.FollowUpDefaultLevel;
				chatSettings.LoadFromProfile(model.SettingsProfile);
			}

			_additionalDataSynchronizer = AdditionalChatDataCollectionSynchronizer.FromOwnerModels(database,
				target, ChatDataParentKind.Chat, target.Id, services);
			Model = model;

			var draftModel = _database.UserInputStates.FindOne(state =>
				state.ChatId == target.Id && state.Kind == UserInputStateKind.Draft);
			if (draftModel is null)
			{
				_userInputSynchronizer = UserInputStateDatabaseSynchronizer.FromTarget(_database,
					target.UserInputState, target.Id, UserInputStateKind.Draft, services);
			}
			else
			{
				_userInputSynchronizer = UserInputStateDatabaseSynchronizer.FromModel(_database, draftModel, services,
					target.UserInputState);
			}

			var editModel = _database.UserInputStates.FindOne(state =>
				state.ChatId == target.Id && state.Kind == UserInputStateKind.Edit);
			if (editModel is null)
			{
				_editUserInputSynchronizer = UserInputStateDatabaseSynchronizer.FromTarget(_database,
					target.EditUserInputState, target.Id, UserInputStateKind.Edit, services);
			}
			else
			{
				_editUserInputSynchronizer = UserInputStateDatabaseSynchronizer.FromModel(_database, editModel, services,
					target.EditUserInputState);
			}

			target.EditMessageId = model.EditMessageId;
			target.PropertyChanged += OnChatPropertyChanged;
		}

		/// <summary>
		/// Updates the database model with the current state of the chat.
		/// </summary>
		public void UpdateModel()
		{
			_database.Chats.Update(Model);
		}

		/// <summary>
		/// Re-reads the committed tree state (root/leaf nodes and last modified date) from the database.
		/// Must be called when a storage transaction has been rolled back: the cached model must not
		/// keep values that were never committed.
		/// </summary>
		public void RestoreTreeState()
		{
			var model = _database.Chats.FindById(Model.Id);
			if (model == null)
				return;

			Model.RootNodeId = model.RootNodeId;
			Model.LeafNodeId = model.LeafNodeId;
			Model.LastModifiedAt = model.LastModifiedAt;
		}

		/// <summary>
		/// Called on every chat property change: copies the mutable chat values into the model.
		/// </summary>
		private void OnChatPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			Model.Title = Target.Title;
			Model.Topic = Target.Topic;
			Model.SubTopic = Target.SubTopic;
			Model.Favorite = Target.Favorite;
			Model.Pinned = Target.Pinned;
			Model.SettingsProfile = _chatSettings.Settings.Id;
			Model.FollowUpDefaultLevel = Target.FollowUpDefaultLevel;

			if (e.PropertyName == nameof(Chat.EditMessageId))
				Model.EditMessageId = Target.EditMessageId;

			_database.Chats.Update(Model);
		}

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
			{
				Target.PropertyChanged -= OnChatPropertyChanged;
				_additionalDataSynchronizer.Dispose();
				_userInputSynchronizer.Dispose();
				_editUserInputSynchronizer.Dispose();
			}
		}
	}
}
