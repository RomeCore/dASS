using System.Collections.Specialized;
using System.ComponentModel;
using LLMDesktopAssistant.Data;
using LLMDesktopAssistant.Data.ChatModels;
using LLMDesktopAssistant.LLM.Domain;

namespace LLMDesktopAssistant.LLM.Services.Storage
{
	/// <summary>
	/// Synchronizes one <see cref="UserInputState"/> (the new-message draft or the edit buffer) with its
	/// <see cref="UserInputStateModel"/> row and with the additional data rows that belong to it.
	/// </summary>
	public class UserInputStateDatabaseSynchronizer : Disposable
	{
		private readonly ChatDatabase _database;
		private readonly UserInputStateModel _model;
		private readonly AdditionalChatDataCollectionSynchronizer _additionalDataSynchronizer;

		/// <summary>
		/// Gets the input state being synchronized.
		/// </summary>
		public UserInputState Target { get; }

		/// <summary>
		/// Gets the database ID of the state row, used as the parent id of its additional data.
		/// </summary>
		public int ModelId => _model.Id;

		/// <summary>
		/// Creates a new state row for the target and subscribes to its changes.
		/// </summary>
		/// <param name="database">The chat database.</param>
		/// <param name="target">The input state to synchronize.</param>
		/// <param name="chatId">The chat that owns the state.</param>
		/// <param name="kind">The role of the row: the draft, the edit buffer or a queued follow-up.</param>
		/// <param name="services">The chat's service scope.</param>
		public static UserInputStateDatabaseSynchronizer FromTarget(ChatDatabase database, UserInputState target,
			int chatId, UserInputStateKind kind, IServiceProvider services)
		{
			var model = new UserInputStateModel
			{
				ChatId = chatId,
				Kind = kind
			};
			CopyToModel(model, target);
			database.UserInputStates.Insert(model);

			var additionalDataSync = AdditionalChatDataCollectionSynchronizer.FromTarget(database, target,
				ChatDataParentKind.UserInput, model.Id, services);
			return new UserInputStateDatabaseSynchronizer(database, target, model, additionalDataSync);
		}

		/// <summary>
		/// Loads the target state from its row and its additional data rows.
		/// </summary>
		/// <param name="database">The chat database.</param>
		/// <param name="model">The persisted state row.</param>
		/// <param name="services">The chat's service scope.</param>
		/// <param name="target">The state to fill in place, or <see langword="null"/> to create a new state.</param>
		public static UserInputStateDatabaseSynchronizer FromModel(ChatDatabase database, UserInputStateModel model,
			IServiceProvider services, UserInputState? target = null)
		{
			target ??= new UserInputState();
			target.SenderLogin = model.SenderLogin ?? string.Empty;
			target.Content = model.Content ?? string.Empty;
			target.Visibility = model.Visibility;
			target.VisibleTo = [.. model.VisibleTo ?? []];
			target.IsVisibleToWhiteList = model.IsVisibleToWhiteList;
			target.CanExecuteCommand = model.CanExecuteCommand;

			var additionalDataSync = AdditionalChatDataCollectionSynchronizer.FromOwnerModels(database, target,
				ChatDataParentKind.UserInput, model.Id, services);
			return new UserInputStateDatabaseSynchronizer(database, target, model, additionalDataSync);
		}

		private UserInputStateDatabaseSynchronizer(ChatDatabase database, UserInputState target,
			UserInputStateModel model, AdditionalChatDataCollectionSynchronizer additionalDataSynchronizer)
		{
			_database = database;
			Target = target;
			_model = model;
			_additionalDataSynchronizer = additionalDataSynchronizer;

			Target.PropertyChanged += OnTargetPropertyChanged;
			Target.VisibleTo.CollectionChanged += OnVisibleToChanged;
		}

		/// <summary>
		/// Deletes the state row and every additional data row of the state, then disposes this synchronizer.
		/// </summary>
		public void Delete()
		{
			ThrowIfDisposed();

			_additionalDataSynchronizer.DeleteAll();
			_database.UserInputStates.Delete(_model.Id);
			Dispose();
		}

		/// <summary>
		/// Removes every persisted input state of a chat together with its additional data rows.
		/// </summary>
		/// <param name="database">The chat database.</param>
		/// <param name="chatId">The chat being deleted.</param>
		public static void DeleteFromDatabase(ChatDatabase database, int chatId)
		{
			var states = database.UserInputStates.Find(state => state.ChatId == chatId).ToList();
			foreach (var state in states)
			{
				AdditionalChatDataCollectionSynchronizer.DeleteFromDatabase(database, ChatDataParentKind.UserInput, state.Id);
				database.UserInputStates.Delete(state.Id);
			}
		}

		private void OnTargetPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			CopyToModel(_model, Target);
			_database.UserInputStates.Update(_model);
		}

		private void OnVisibleToChanged(object? sender, NotifyCollectionChangedEventArgs e)
		{
			_model.VisibleTo = [.. Target.VisibleTo];
			_database.UserInputStates.Update(_model);
		}

		private static void CopyToModel(UserInputStateModel model, UserInputState target)
		{
			model.SenderLogin = target.SenderLogin;
			model.Content = target.Content;
			model.Visibility = target.Visibility;
			model.VisibleTo = [.. target.VisibleTo];
			model.IsVisibleToWhiteList = target.IsVisibleToWhiteList;
			model.CanExecuteCommand = target.CanExecuteCommand;
		}

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
			{
				Target.PropertyChanged -= OnTargetPropertyChanged;
				Target.VisibleTo.CollectionChanged -= OnVisibleToChanged;
				_additionalDataSynchronizer.Dispose();
			}
		}
	}
}
