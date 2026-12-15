namespace LLMDesktopAssistant.Addons.MVVM.Elements
{
	/// <summary>
	/// A block change element that edits the model override of an addon with a model selector,
	/// rendered inside the card body rather than in the header.
	/// </summary>
	public class AddonCardModelSelectorBlock<TAddon, TChange> : AddonCardBlockChange
		where TAddon : AddonChangedBase<TAddon, TChange>
		where TChange : AddonChangeBase, new()
	{
		private readonly AddonCardContext<TAddon, TChange> _context;
		private readonly Func<TAddon, string?> _getDefinitionModel;
		private readonly Func<TChange, string?> _getModelOverride;
		private readonly Action<TChange, string?> _setModelOverride;

		/// <summary>
		/// Initializes a new instance of the <see cref="AddonCardModelSelectorBlock{TAddon, TChange}"/> class.
		/// </summary>
		public AddonCardModelSelectorBlock(AddonCardContext<TAddon, TChange> context,
			Func<TAddon, string?> getDefinitionModel,
			Func<TChange, string?> getModelOverride,
			Action<TChange, string?> setModelOverride)
		{
			_context = context;
			_getDefinitionModel = getDefinitionModel;
			_getModelOverride = getModelOverride;
			_setModelOverride = setModelOverride;

			Content = new AddonCardModelSelectorViewModel(this,
				get: () => SelectedModel,
				set: value => SelectedModel = value,
				canEdit: () => CanEdit);

			if (CanEdit)
			{
				_context.PropertyChanged += Context_PropertyChanged;
				_context.SetConfig!.PropertyChanged += SetConfig_PropertyChanged;
			}

			SyncIsChanged();
		}

		public bool CanEdit => _context.SetConfig is not null;

		public string SelectedModel
		{
			get
			{
				if (_context.Change is TChange change && _getModelOverride(change) is { Length: > 0 } model)
					return model;

				return _getDefinitionModel(_context.Addon) ?? string.Empty;
			}
			set
			{
				if (!CanEdit || SelectedModel == value)
					return;

				if (string.IsNullOrEmpty(value))
				{
					if (_context.Change is TChange change)
						_setModelOverride(change, null);
				}
				else
				{
					_setModelOverride(_context.EnsureChange(), value);
				}

				RaisePropertyChanged(nameof(SelectedModel));
				SyncIsChanged();
			}
		}

		protected void SyncIsChanged()
		{
			IsChanged = _context.Change is TChange change && !string.IsNullOrEmpty(_getModelOverride(change));
		}

		protected override void ResetCore()
		{
			base.ResetCore();

			if (_context.Change != null)
			{
				_setModelOverride(_context.Change, null);
				RaisePropertyChanged(nameof(SelectedModel));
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
				RaisePropertyChanged(nameof(SelectedModel));
				SyncIsChanged();
			}
		}

		private void SetConfig_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			RaisePropertyChanged(nameof(SelectedModel));
		}
	}
}
