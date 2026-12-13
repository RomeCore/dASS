using System.ComponentModel;
using Material.Icons;

namespace LLMDesktopAssistant.Addons.MVVM.Elements
{
	/// <summary>
	/// The view model of the visibility selector of an addon card: a collapsed glyph that stands for the
	/// current state and a list that carries the names, so the control reads as an action until it is opened.
	/// </summary>
	/// <remarks>
	/// A group card passes a getter that answers <see langword="null"/> while its children disagree; the
	/// selector then shows the mixed glyph instead of a state, which is how the group selector of every
	/// other overridable property behaves.
	/// </remarks>
	[ViewModelFor(typeof(AddonCardVisibilitySwitchView))]
	public sealed class AddonCardVisibilitySwitchViewModel : NotifyPropertyChanged
	{
		private readonly INotifyPropertyChanged _source;
		private readonly Func<AddonVisibility?> _get;
		private readonly Action<AddonVisibility> _set;
		private readonly Func<bool> _canEdit;

		/// <summary>
		/// Initializes a new instance of the <see cref="AddonCardVisibilitySwitchViewModel"/> class.
		/// </summary>
		/// <param name="source">The element that owns the selector.</param>
		/// <param name="options">The selectable states.</param>
		/// <param name="get">Reads the effective visibility of the addon, or <see langword="null"/> while a group's children disagree.</param>
		/// <param name="set">Writes the visibility chosen by the user.</param>
		/// <param name="canEdit">Whether the state can be changed here.</param>
		public AddonCardVisibilitySwitchViewModel(INotifyPropertyChanged source,
			IReadOnlyList<AddonCardVisibilityOption> options,
			Func<AddonVisibility?> get, Action<AddonVisibility> set, Func<bool> canEdit)
		{
			_source = source;
			Options = options;
			_get = get;
			_set = set;
			_canEdit = canEdit;

			_source.PropertyChanged += Source_PropertyChanged;
		}

		/// <summary>
		/// Gets the selectable states.
		/// </summary>
		public IReadOnlyList<AddonCardVisibilityOption> Options { get; }

		/// <summary>
		/// Gets or sets the option that stands for the current visibility, or <see langword="null"/> while the
		/// children of a group disagree.
		/// </summary>
		public AddonCardVisibilityOption? SelectedOption
		{
			get => _get() is { } visibility ? Options.FirstOrDefault(option => option.Value == visibility) : null;
			set
			{
				if (value is null || value.Value == _get())
					return;

				_set(value.Value);
				Refresh();
			}
		}

		/// <summary>
		/// Gets a value indicating whether the selector stands for children that disagree.
		/// </summary>
		public bool IsMixed => _get() is null;

		/// <summary>
		/// Gets a value indicating whether the selector is editable.
		/// </summary>
		public bool CanEdit => _canEdit();

		/// <summary>
		/// Gets the glyph shown while the children of a group disagree, or while the panel is collapsed and
		/// no state is chosen yet.
		/// </summary>
		public VisualIconKind MixedIcon => MaterialIconKind.MinusCircle;

		/// <inheritdoc/>
		public void Refresh()
		{
			RaisePropertyChanged(nameof(SelectedOption));
			RaisePropertyChanged(nameof(IsMixed));
			RaisePropertyChanged(nameof(CanEdit));
		}

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
				_source.PropertyChanged -= Source_PropertyChanged;
		}

		private void Source_PropertyChanged(object? sender, PropertyChangedEventArgs e) => Refresh();
	}
}
