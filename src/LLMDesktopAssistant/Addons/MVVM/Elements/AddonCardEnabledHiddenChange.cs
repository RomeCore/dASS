using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Addons.MVVM.Elements
{
	/// <summary>
	/// A card change element that edits the <see cref="AddonChangeBase.Enabled"/> and
	/// <see cref="AddonChangeBase.Visibility"/> overrides of an addon with two switches:
	/// the first toggles the addon on and off, the second switches it between
	/// <see cref="AddonVisibility.Visible"/> and <see cref="AddonVisibility.Adaptive"/>.
	/// </summary>
	/// <typeparam name="TAddon">The type of the addon the element is bound to.</typeparam>
	/// <typeparam name="TChange">The type of the change object created by the element.</typeparam>
	public class AddonCardEnabledHiddenChange<TAddon, TChange> : AddonCardChange, IAddonCardEnabledHiddenChange
		where TAddon : AddonChangedBase<TAddon, TChange>
		where TChange : AddonChangeBase, new()
	{
		private readonly AddonCardContext<TAddon, TChange> _context;

		/// <summary>
		/// Initializes a new instance of the <see cref="AddonCardEnabledHiddenChange{TAddon, TChange}"/> class.
		/// </summary>
		/// <param name="context">The context that stores the addon, its set configuration and its change object.</param>
		public AddonCardEnabledHiddenChange(AddonCardContext<TAddon, TChange> context)
		{
			_context = context;

			Content = new AddonCardStateTogglesViewModel(this,
				new AddonCardStateToggleViewModel(
					Locale.GetKey("card.state.enabled"), isThreeState: false,
					get: () => IsEnabled,
					set: value => { if (value is bool enabled) IsEnabled = enabled; },
					canEdit: () => CanEdit),
				new AddonCardVisibilitySwitchViewModel(this, AddonCardVisibilityOption.Standard,
					get: () => EffectiveVisibility,
					set: value => EffectiveVisibility = value,
					canEdit: () => CanEdit));

			if (CanEdit)
			{
				_context.PropertyChanged += Context_PropertyChanged;
				_context.SetConfig!.PropertyChanged += SetConfig_PropertyChanged;
			}

			SyncIsChanged();
		}

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
			{
				(Content as IDisposable)?.Dispose();

				if (CanEdit)
				{
					_context.PropertyChanged -= Context_PropertyChanged;
					_context.SetConfig!.PropertyChanged -= SetConfig_PropertyChanged;
				}
			}
		}

		private void Context_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (e.PropertyName is nameof(AddonCardContext<,>.Change))
			{
				RaisePropertyChanged(nameof(IsEnabled));
				RaisePropertyChanged(nameof(EffectiveVisibility));
				SyncIsChanged();
			}
		}

		private void SetConfig_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (e.PropertyName is nameof(AddonSetConfigurationBase<>.EnabledByDefault))
				RaisePropertyChanged(nameof(IsEnabled));

			if (e.PropertyName is nameof(AddonSetConfigurationBase<>.VisibilityByDefault))
				RaisePropertyChanged(nameof(EffectiveVisibility));
		}

		/// <summary>
		/// Gets a value indicating whether the element is allowed to edit the change.
		/// Fixed addons are always enabled and never hidden, so both values are read-only for them.
		/// </summary>
		public bool CanEdit => !_context.Addon.IsFixed && _context.SetConfig is not null;

		/// <summary>
		/// Gets or sets the effective enabled state. Fixed addons are always enabled.
		/// </summary>
		public bool IsEnabled
		{
			get => _context.Addon.IsFixed ? true :
				_context.Change?.Enabled ?? _context.Addon.Enabled ?? _context.SetConfig?.EnabledByDefault ?? true;
			set
			{
				if (!CanEdit || IsEnabled == value)
					return;

				var change = _context.EnsureChange();
				change.Enabled = value;
				RaisePropertyChanged(nameof(IsEnabled));
				SyncIsChanged();
			}
		}

		/// <summary>
		/// Gets the visibility the addon resolves to: the override, else the declared value, else the default
		/// of the set. Fixed addons are always fully visible.
		/// </summary>
		public AddonVisibility EffectiveVisibility
		{
			get => _context.Addon.IsFixed ? AddonVisibility.Visible :
				_context.Change?.Visibility ?? _context.Addon.Visibility
					?? _context.SetConfig?.VisibilityByDefault ?? AddonVisibility.Visible;
			set
			{
				if (!CanEdit || EffectiveVisibility == value)
					return;

				var change = _context.EnsureChange();
				change.Visibility = value;
				RaisePropertyChanged(nameof(EffectiveVisibility));
				SyncIsChanged();
			}
		}

		protected void SyncIsChanged()
		{
			IsChanged = _context.Change?.Enabled is not null || _context.Change?.Visibility is not null;
		}

		/// <inheritdoc/>
		protected override void ResetCore()
		{
			base.ResetCore();

			if (_context.Change != null)
			{
				_context.Change.Enabled = null;
				_context.Change.Visibility = null;
				RaisePropertyChanged(nameof(IsEnabled));
				RaisePropertyChanged(nameof(EffectiveVisibility));
			}

			SyncIsChanged();
		}

	}
}
