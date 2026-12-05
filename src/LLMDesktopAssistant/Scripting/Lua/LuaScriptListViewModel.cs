using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.MVVM;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The addon list of the Lua scripts page: the generic list plus the live count of the scripts of this chat
	/// that failed to load or are blocked, and the filter that shows only them.
	/// </summary>
	/// <remarks>
	/// The count is what makes a problem discoverable in a long list, because a broken script is one card among
	/// dozens and, since the list groups by pack, it is hidden inside a collapsed group. The filter switches itself
	/// off when the last problem is gone: a filter that selects nothing would leave the page looking empty.
	/// </remarks>
	public sealed class LuaScriptListViewModel : AddonListViewModel<LuaScriptInfo, LuaScriptChange>
	{
		private readonly LuaScriptTree? _tree;
		private int _problemCount;

		/// <summary>
		/// Initializes a new instance of the <see cref="LuaScriptListViewModel"/> class.
		/// </summary>
		/// <param name="services">The services of the chat.</param>
		/// <param name="contextBuilder">The builder of the card context of one script.</param>
		public LuaScriptListViewModel(IServiceProvider services,
			Func<AddonListViewModel<LuaScriptInfo, LuaScriptChange>, LuaScriptInfo,
				AddonCardContext<LuaScriptInfo, LuaScriptChange>>? contextBuilder)
			: base(services, null, AddonKind.LuaScript, contextBuilder)
		{
			if (services.GetService<LuaService>() is not { } lua)
				return;

			_tree = lua.Scripts;
			_tree.StatusesChanged += OnStatusesChanged;
			CountProblems(_tree.Statuses);
		}

		/// <summary>
		/// Gets or sets a value indicating whether the list shows only the scripts that failed or are blocked.
		/// </summary>
		public bool OnlyProblems
		{
			get;
			set
			{
				if (!SetProperty(ref field, value))
					return;

				AdditionalFilter = value ? MatchesProblem : null;
				RefreshFilter();
			}
		}

		/// <summary>
		/// Gets a value indicating whether at least one script of this chat has a problem.
		/// </summary>
		public bool HasProblems => _problemCount > 0;

		/// <summary>
		/// Gets the text of the counter shown next to the refresh button.
		/// </summary>
		public LocaleKeyBase ProblemText => Locale.GetConstKey(Locale.Format("settings.scripts.problems", _problemCount));

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing && _tree is not null)
				_tree.StatusesChanged -= OnStatusesChanged;
		}

		private void OnStatusesChanged(IReadOnlyDictionary<string, LuaScriptLoadStatus> statuses) =>
			UIDispatcher.Post(() =>
			{
				if (Disposed)
					return;

				CountProblems(statuses);

				if (_problemCount == 0)
				{
					OnlyProblems = false;
					return;
				}

				if (OnlyProblems)
					RefreshFilter();
			});

		private void CountProblems(IReadOnlyDictionary<string, LuaScriptLoadStatus> statuses)
		{
			var count = statuses.Values.Count(status => status.IsProblem && !status.IsNative);
			if (count == _problemCount)
				return;

			_problemCount = count;
			RaisePropertyChanged(nameof(HasProblems));
			RaisePropertyChanged(nameof(ProblemText));
		}

		private bool MatchesProblem(LuaScriptInfo addon) =>
			_tree?.GetStatus(addon.Key, addon.IsNative).IsProblem == true;
	}
}
