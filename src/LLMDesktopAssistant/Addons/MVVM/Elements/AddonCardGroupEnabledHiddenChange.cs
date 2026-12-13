using System.ComponentModel;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Addons.MVVM.Elements
{
	/// <summary>
	/// The aggregate enabled and visibility change of a group card: a three-state toggle for enablement and a
	/// selector that shows the joined visibility of the visible children of the group.
	/// </summary>
	/// <remarks>
	/// The element pairs itself with the state elements of the children by
	/// <see cref="IAddonCardEnabledHiddenChange"/>. Every aggregate value is computed over the children
	/// that are currently visible, a click writes the value only to the children whose effective value
	/// differs, and fixed (or read-only) children are excluded from both the value and the write.
	/// </remarks>
	public class AddonCardGroupEnabledHiddenChange : AddonCardChange
	{
		private readonly ImmutableList<(AddonCardViewModel Child, IAddonCardEnabledHiddenChange State)> _states;
		private bool _syncing;

		/// <summary>
		/// Initializes a new instance of the <see cref="AddonCardGroupEnabledHiddenChange"/> class.
		/// </summary>
		/// <param name="children">The cards of the children of the group.</param>
		public AddonCardGroupEnabledHiddenChange(ImmutableList<AddonCardViewModel> children)
		{
			_states = [.. children
				.Select(child => (Child: child, State: child.Changes.OfType<IAddonCardEnabledHiddenChange>().FirstOrDefault()))
				.Where(pair => pair.State is not null)
				.Select(pair => (pair.Child, pair.State!))];

			Content = new AddonCardStateTogglesViewModel(this,
				new AddonCardStateToggleViewModel(
					Locale.GetKey("card.group.enabled"), isThreeState: true,
					get: () => EnabledState,
					set: value => EnabledState = value,
					canEdit: () => CanToggle),
				new AddonCardVisibilitySwitchViewModel(this, AddonCardVisibilityOption.Standard,
					get: () => VisibilityState,
					set: value => VisibilityState = value,
					canEdit: () => CanToggle));

			foreach (var (child, state) in _states)
			{
				child.PropertyChanged += Child_PropertyChanged;

				if (state is INotifyPropertyChanged notifier)
					notifier.PropertyChanged += State_PropertyChanged;
			}

			SyncIsChanged();
		}

		/// <summary>
		/// Gets a value indicating whether any visible child can be edited, i.e. whether the toggles
		/// are usable.
		/// </summary>
		public bool CanToggle => _states.Any(pair => pair.Child.IsVisible && pair.State.CanEdit);

		/// <summary>
		/// Gets or sets the aggregate enabled state: <see langword="true"/> when every editable visible
		/// child is enabled, <see langword="false"/> when none of them is, and <see langword="null"/>
		/// when the states are mixed.
		/// </summary>
		public bool? EnabledState
		{
			get => Aggregate(state => state.IsEnabled);
			set
			{
				if (_syncing || !CanToggle)
					return;

				// The click cycles the group: an enabled group gets disabled, everything else gets enabled.
				Apply(state => state.IsEnabled,
					(state, target) => state.IsEnabled = target,
					Aggregate(state => state.IsEnabled) != true);
			}
		}

		/// <summary>
		/// Gets the visibility the editable visible children of the group share, or <see langword="null"/> while
		/// they disagree or nothing is editable. Setting it writes the value into every child that differs.
		/// </summary>
		public AddonVisibility? VisibilityState
		{
			get
			{
				AddonVisibility? result = null;
				var has = false;

				foreach (var (child, state) in _states)
				{
					if (!child.IsVisible || !state.CanEdit)
						continue;

					if (!has)
					{
						result = state.EffectiveVisibility;
						has = true;
					}
					else if (result != state.EffectiveVisibility)
					{
						return null;
					}
				}

				return result;
			}
			set
			{
				if (_syncing || value is null || !CanToggle)
					return;

				_syncing = true;

				try
				{
					foreach (var (child, state) in _states)
					{
						if (!child.IsVisible || !state.CanEdit || state.EffectiveVisibility == value.Value)
							continue;

						state.EffectiveVisibility = value.Value;
					}
				}
				finally
				{
					_syncing = false;
				}

				RaiseStateChanged();
			}
		}

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
			{
				(Content as IDisposable)?.Dispose();

				foreach (var (child, state) in _states)
				{
					child.PropertyChanged -= Child_PropertyChanged;

					if (state is INotifyPropertyChanged notifier)
						notifier.PropertyChanged -= State_PropertyChanged;
				}
			}
		}

		/// <inheritdoc/>
		protected override void ResetCore()
		{
			base.ResetCore();

			foreach (var (child, state) in _states)
			{
				if (child.IsVisible && state.IsChanged)
					state.ResetCommand?.Execute(null);
			}

			SyncIsChanged();
		}

		private bool? Aggregate(Func<IAddonCardEnabledHiddenChange, bool> selector)
		{
			bool has = false, all = true, any = false;

			foreach (var (child, state) in _states)
			{
				if (!child.IsVisible || !state.CanEdit)
					continue;

				has = true;
				var value = selector(state);
				all &= value;
				any |= value;
			}

			if (!has)
				return null;

			return all ? true : any ? null : false;
		}

		private void Apply(Func<IAddonCardEnabledHiddenChange, bool> get,
			Action<IAddonCardEnabledHiddenChange, bool> set, bool target)
		{
			_syncing = true;

			try
			{
				foreach (var (child, state) in _states)
				{
					if (!child.IsVisible || !state.CanEdit || get(state) == target)
						continue;

					set(state, target);
				}
			}
			finally
			{
				_syncing = false;
			}

			RaiseStateChanged();
		}

		private void RaiseStateChanged()
		{
			RaisePropertyChanged(nameof(CanToggle));
			RaisePropertyChanged(nameof(EnabledState));
			RaisePropertyChanged(nameof(VisibilityState));
			SyncIsChanged();
		}

		private void Child_PropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName is nameof(AddonCardViewModel.IsVisible))
				RaiseStateChanged();
		}

		private void State_PropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName is nameof(IAddonCardEnabledHiddenChange.IsEnabled) or nameof(IAddonCardEnabledHiddenChange.EffectiveVisibility))
				RaiseStateChanged();
			else if (e.PropertyName is nameof(IAddonCardChange.IsChanged))
				SyncIsChanged();
		}

		private void SyncIsChanged()
		{
			IsChanged = _states.Any(pair => pair.Child.IsVisible && pair.State.IsChanged);
		}
	}
}
