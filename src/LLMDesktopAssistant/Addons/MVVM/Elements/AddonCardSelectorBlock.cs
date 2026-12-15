namespace LLMDesktopAssistant.Addons.MVVM.Elements
{
	/// <summary>
	/// A block change element that edits a single override of an addon with a selector,
	/// rendered inside the card body rather than in the header.
	/// </summary>
	public class AddonCardSelectorBlock<TAddon, TChange, TValue> : AddonCardBlockChange
		where TAddon : AddonChangedBase<TAddon, TChange>
		where TChange : AddonChangeBase, new()
	{
		private static readonly EqualityComparer<TValue> _comparer = EqualityComparer<TValue>.Default;

		private readonly AddonCardContext<TAddon, TChange> _context;
		private readonly Func<TAddon, TValue> _getReference;
		private readonly Func<TChange, TValue> _getOverride;
		private readonly Action<TChange, TValue> _setOverride;

		/// <summary>
		/// Initializes a new instance of the <see cref="AddonCardSelectorBlock{TAddon, TChange, TValue}"/> class.
		/// </summary>
		public AddonCardSelectorBlock(AddonCardContext<TAddon, TChange> context,
			IReadOnlyList<AddonCardSelectorOption<TValue>> options,
			Func<TAddon, TValue> getReference,
			Func<TChange, TValue> getOverride,
			Action<TChange, TValue> setOverride)
		{
			_context = context;
			_getReference = getReference;
			_getOverride = getOverride;
			_setOverride = setOverride;

			Options = [.. options];
			Content = new AddonCardSelectorViewModel(this,
				[.. Options.Cast<IAddonCardSelectorOption>()],
				placeholder: null,
				get: () => SelectedOption,
				set: value => SelectedOption = (AddonCardSelectorOption<TValue>?)value,
				canEdit: () => CanEdit);

			if (CanEdit)
			{
				_context.PropertyChanged += Context_PropertyChanged;
				_context.SetConfig!.PropertyChanged += SetConfig_PropertyChanged;
			}

			SyncIsChanged();
		}

		/// <summary>
		/// Gets a value indicating whether the element is allowed to edit the change.
		/// </summary>
		public bool CanEdit => _context.SetConfig is not null;

		/// <summary>
		/// Gets the available selectable options.
		/// </summary>
		public ImmutableList<AddonCardSelectorOption<TValue>> Options { get; }

		/// <summary>
		/// Gets the effective value of the edited field.
		/// </summary>
		public TValue EffectiveValue
		{
			get
			{
				if (_context.Change is TChange change)
				{
					var value = _getOverride(change);
					if (!IsNone(value))
						return value;
				}

				return _getReference(_context.Addon);
			}
		}

		/// <summary>
		/// Gets or sets the selected option.
		/// </summary>
		public AddonCardSelectorOption<TValue>? SelectedOption
		{
			get => Options.FirstOrDefault(o => _comparer.Equals(o.Value, EffectiveValue));
			set
			{
				if (!CanEdit || value is null || _comparer.Equals(value.Value, EffectiveValue))
					return;

				_setOverride(_context.EnsureChange(), value.Value);
				RaisePropertyChanged(nameof(SelectedOption));
				RaisePropertyChanged(nameof(EffectiveValue));
				SyncIsChanged();
			}
		}

		/// <summary>
		/// Sets the override value.
		/// </summary>
		public void SetEffectiveValue(TValue value)
		{
			if (!CanEdit || _comparer.Equals(value, EffectiveValue))
				return;

			_setOverride(_context.EnsureChange(), value);
			RaisePropertyChanged(nameof(SelectedOption));
			RaisePropertyChanged(nameof(EffectiveValue));
			SyncIsChanged();
		}

		protected void SyncIsChanged()
		{
			IsChanged = _context.Change is TChange change && !IsNone(_getOverride(change));
		}

		/// <inheritdoc/>
		protected override void ResetCore()
		{
			base.ResetCore();

			if (_context.Change != null)
			{
				_setOverride(_context.Change, default!);
				RaisePropertyChanged(nameof(SelectedOption));
				RaisePropertyChanged(nameof(EffectiveValue));
			}

			SyncIsChanged();
		}

		/// <inheritdoc/>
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
				RaisePropertyChanged(nameof(SelectedOption));
				RaisePropertyChanged(nameof(EffectiveValue));
				SyncIsChanged();
			}
		}

		private void SetConfig_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			RaisePropertyChanged(nameof(SelectedOption));
			RaisePropertyChanged(nameof(EffectiveValue));
		}

		private static bool IsNone(TValue value) => _comparer.Equals(value, default);
	}
}
