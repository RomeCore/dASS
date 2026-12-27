using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.Services.Storage;

namespace LLMDesktopAssistant.LLM.Services
{
	/// <inheritdoc cref="IFollowUpChatMessageQueue"/>
	/// <remarks>
	/// The queue is persisted as one <see cref="Data.ChatModels.FollowUpMessageModel"/> row per entry, each carrying a
	/// <see cref="Data.ChatModels.UserInputStateModel"/> row of kind
	/// <see cref="Data.ChatModels.UserInputStateKind.FollowUp"/> whose additional data lives in its own rows.
	/// </remarks>
	[ChatService(typeof(IFollowUpChatMessageQueue))]
	public class FollowUpChatMessageQueueService(Chat chat, IChatCreationConfig config, IServiceProvider services)
		: Disposable, IFollowUpChatMessageQueue
	{
		private readonly Lock _gate = new();
		private readonly List<FollowUpMessage> _messages = [];
		private readonly Dictionary<FollowUpMessage, FollowUpMessageDatabaseSynchronizer> _syncs = [];
		private bool _loaded;
		private int _nextOrder;

		/// <summary>
		/// The entry a drain currently owns. Runtime only: it covers the window between taking the head and its message
		/// reaching the history, and must not survive a restart.
		/// </summary>
		private FollowUpMessage? _inFlight;

		/// <inheritdoc/>
		public int Count
		{
			get
			{
				EnsureLoaded();
				lock (_gate)
					return _messages.Count;
			}
		}

		/// <inheritdoc/>
		public bool HasAny => Count > 0;

		/// <inheritdoc/>
		public IReadOnlyList<FollowUpMessage> Entries
		{
			get
			{
				EnsureLoaded();
				lock (_gate)
					return [.. _messages];
			}
		}

		/// <inheritdoc/>
		public FollowUpInjectionLevel DefaultLevel
		{
			get => chat.FollowUpDefaultLevel;
			set => chat.FollowUpDefaultLevel = value;
		}

		/// <inheritdoc/>
		public FollowUpInjectionLevel? MinLevel
		{
			get
			{
				EnsureLoaded();
				lock (_gate)
				{
					if (_messages.Count == 0)
						return null;

					var min = (int)_messages[0].Level;
					for (var i = 1; i < _messages.Count; i++)
						min = Math.Min(min, (int)_messages[i].Level);

					return (FollowUpInjectionLevel)min;
				}
			}
		}

		/// <inheritdoc/>
		public event Action? Changed;

		/// <inheritdoc/>
		public bool HasEligible(FollowUpInjectionLevel barrier) => MinLevel is { } min && min <= barrier;

		/// <inheritdoc/>
		public FollowUpMessage Enqueue(UserInputState input, FollowUpInjectionLevel level, bool generateIntent,
			bool canExecuteCommand)
		{
			EnsureLoaded();

			var entry = new FollowUpMessage
			{
				Level = level,
				GenerateIntent = generateIntent,
				CreatedAt = DateTime.Now,
				UserInput = input
			};

			lock (_gate)
			{
				var sync = FollowUpMessageDatabaseSynchronizer.FromTarget(config.Database, entry, config.ChatId,
					_nextOrder++, services);
				_syncs[entry] = sync;
				_messages.Add(entry);
			}

			Changed?.Invoke();
			return entry;
		}

		/// <inheritdoc/>
		public bool TryBeginNext(out FollowUpMessage entry)
		{
			EnsureLoaded();

			lock (_gate)
			{
				entry = null!;

				if (_inFlight is not null)
					return false;

				var head = _messages.FirstOrDefault();
				if (head is null)
					return false;

				_inFlight = head;
				entry = head;
				return true;
			}
		}

		/// <inheritdoc/>
		public void Complete(FollowUpMessage entry)
		{
			bool removed;

			lock (_gate)
			{
				if (ReferenceEquals(_inFlight, entry))
					_inFlight = null;

				removed = _messages.Remove(entry);
				if (removed && _syncs.Remove(entry, out var sync))
					sync.Delete();
			}

			if (removed)
				Changed?.Invoke();
		}

		/// <inheritdoc/>
		public void Abandon(FollowUpMessage entry)
		{
			lock (_gate)
			{
				if (ReferenceEquals(_inFlight, entry))
					_inFlight = null;
			}
		}

		/// <inheritdoc/>
		public void Remove(FollowUpMessage entry)
		{
			bool removed;

			lock (_gate)
			{
				if (ReferenceEquals(_inFlight, entry))
					_inFlight = null;

				removed = _messages.Remove(entry);
				if (removed && _syncs.Remove(entry, out var sync))
					sync.Delete();
			}

			if (removed)
			{
				entry.UserInput.Dispose();
				Changed?.Invoke();
			}
		}

		/// <inheritdoc/>
		public void Clear()
		{
			List<FollowUpMessage> removed;

			lock (_gate)
			{
				_inFlight = null;
				removed = [.. _messages];
				_messages.Clear();

				foreach (var sync in _syncs.Values)
					sync.Delete();
				_syncs.Clear();
			}

			foreach (var entry in removed)
				entry.UserInput.Dispose();

			Changed?.Invoke();
		}

		private void EnsureLoaded()
		{
			if (_loaded)
				return;

			lock (_gate)
			{
				if (_loaded)
					return;

				_loaded = true;
				var models = config.Database.FollowUpMessages
					.Find(model => model.ChatId == config.ChatId)
					.OrderBy(model => model.Order)
					.ThenBy(model => model.Id)
					.ToList();

				foreach (var model in models)
				{
					var sync = FollowUpMessageDatabaseSynchronizer.FromModel(config.Database, model, services);
					_syncs[sync.Target] = sync;
					_messages.Add(sync.Target);
					_nextOrder = Math.Max(_nextOrder, model.Order + 1);
				}
			}
		}

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (!disposing)
				return;

			List<FollowUpMessage> entries;

			lock (_gate)
			{
				_inFlight = null;
				entries = [.. _messages];
				_messages.Clear();

				foreach (var sync in _syncs.Values)
					sync.Dispose();
				_syncs.Clear();
			}

			foreach (var entry in entries)
				entry.UserInput.Dispose();

			Changed = null;
		}
	}
}
