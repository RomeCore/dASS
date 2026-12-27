using System.ComponentModel;
using LLMDesktopAssistant.Data;
using LLMDesktopAssistant.Data.ChatModels;
using LLMDesktopAssistant.LLM.Domain;

namespace LLMDesktopAssistant.LLM.Services.Storage
{
	/// <summary>
	/// Synchronizes one pending follow-up with its <see cref="FollowUpMessageModel"/> row and with the
	/// <see cref="UserInputState"/> row (and additional data rows) that carry the composed message.
	/// </summary>
	public class FollowUpMessageDatabaseSynchronizer : Disposable
	{
		private readonly ChatDatabase _database;
		private readonly FollowUpMessageModel _model;
		private readonly IServiceProvider _services;
		private UserInputStateDatabaseSynchronizer _inputSynchronizer;

		/// <summary>
		/// Gets the follow-up being synchronized.
		/// </summary>
		public FollowUpMessage Target { get; }

		/// <summary>
		/// Creates the rows for a newly queued follow-up.
		/// </summary>
		/// <param name="database">The chat database.</param>
		/// <param name="target">The follow-up entry.</param>
		/// <param name="chatId">The chat that owns the queue.</param>
		/// <param name="order">The position of the entry in the queue.</param>
		/// <param name="services">The chat's service scope.</param>
		public static FollowUpMessageDatabaseSynchronizer FromTarget(ChatDatabase database, FollowUpMessage target,
			int chatId, int order, IServiceProvider services)
		{
			var inputSynchronizer = UserInputStateDatabaseSynchronizer.FromTarget(database, target.UserInput, chatId,
				UserInputStateKind.FollowUp, services);
			var model = new FollowUpMessageModel
			{
				ChatId = chatId,
				Order = order,
				InputStateId = inputSynchronizer.ModelId,
				CreatedAt = target.CreatedAt,
				Level = target.Level,
				GenerateIntent = target.GenerateIntent
			};
			database.FollowUpMessages.Insert(model);
			return new FollowUpMessageDatabaseSynchronizer(database, target, model, inputSynchronizer, services);
		}

		/// <summary>
		/// Loads one queued follow-up from its row and the state row it references.
		/// </summary>
		/// <param name="database">The chat database.</param>
		/// <param name="model">The persisted follow-up row.</param>
		/// <param name="services">The chat's service scope.</param>
		public static FollowUpMessageDatabaseSynchronizer FromModel(ChatDatabase database,
			FollowUpMessageModel model, IServiceProvider services)
		{
			var stateModel = database.UserInputStates.FindById(model.InputStateId)
				?? throw new InvalidOperationException(
					$"Follow-up {model.Id} references a missing user input state {model.InputStateId}.");

			var inputSynchronizer = UserInputStateDatabaseSynchronizer.FromModel(database, stateModel, services);
			var target = new FollowUpMessage
			{
				CreatedAt = model.CreatedAt,
				Level = model.Level,
				GenerateIntent = model.GenerateIntent,
				UserInput = inputSynchronizer.Target
			};
			return new FollowUpMessageDatabaseSynchronizer(database, target, model, inputSynchronizer, services);
		}

		private FollowUpMessageDatabaseSynchronizer(ChatDatabase database, FollowUpMessage target,
			FollowUpMessageModel model, UserInputStateDatabaseSynchronizer inputSynchronizer, IServiceProvider services)
		{
			_database = database;
			Target = target;
			_model = model;
			_inputSynchronizer = inputSynchronizer;
			_services = services;

			Target.PropertyChanged += OnTargetPropertyChanged;
		}

		/// <summary>
		/// Updates the persisted position of the entry.
		/// </summary>
		/// <param name="order">The new position.</param>
		public void UpdateOrder(int order)
		{
			if (_model.Order == order)
				return;

			_model.Order = order;
			_database.FollowUpMessages.Update(_model);
		}

		/// <summary>
		/// Deletes the follow-up row, its state row and the state's additional data rows, then disposes this
		/// synchronizer. The in-memory state is left for the caller to dispose or hand over.
		/// </summary>
		public void Delete()
		{
			ThrowIfDisposed();

			_inputSynchronizer.Delete();
			_database.FollowUpMessages.Delete(_model.Id);
			Dispose();
		}

		/// <summary>
		/// Removes every persisted follow-up of a chat together with its state row and additional data rows.
		/// </summary>
		/// <param name="database">The chat database.</param>
		/// <param name="chatId">The chat being deleted.</param>
		public static void DeleteFromDatabase(ChatDatabase database, int chatId)
		{
			var models = database.FollowUpMessages.Find(model => model.ChatId == chatId).ToList();
			foreach (var model in models)
			{
				var stateModel = database.UserInputStates.FindById(model.InputStateId);
				if (stateModel is not null)
				{
					AdditionalChatDataCollectionSynchronizer.DeleteFromDatabase(database, ChatDataParentKind.UserInput,
						stateModel.Id);
					database.UserInputStates.Delete(stateModel.Id);
				}

				database.FollowUpMessages.Delete(model.Id);
			}
		}

		private void OnTargetPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == nameof(FollowUpMessage.UserInput))
			{
				_inputSynchronizer.Delete();
				_inputSynchronizer = UserInputStateDatabaseSynchronizer.FromTarget(_database, Target.UserInput,
					_model.ChatId, UserInputStateKind.FollowUp, _services);
				_model.InputStateId = _inputSynchronizer.ModelId;
			}
			else
			{
				_model.CreatedAt = Target.CreatedAt;
				_model.Level = Target.Level;
				_model.GenerateIntent = Target.GenerateIntent;
			}

			_database.FollowUpMessages.Update(_model);
		}

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
			{
				Target.PropertyChanged -= OnTargetPropertyChanged;
				_inputSynchronizer.Dispose();
			}
		}
	}
}
