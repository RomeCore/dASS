using System.ComponentModel;
using Avalonia.Media;
using LLMDesktopAssistant.Localization;
using Material.Icons;

namespace LLMDesktopAssistant.Addons.MVVM.Elements
{
	/// <summary>
	/// The chip of a group card that shows how many children the group has, how many of them are enabled and,
	/// while the search query hides some of them, how many of them are visible. The chip updates itself live.
	/// </summary>
	public class AddonCardGroupCountChip : AddonCardElementBase, IAddonCardChip
	{
		private readonly ImmutableList<AddonCardViewModel> _children;
		private LocaleKeyBase? _label;

		/// <summary>
		/// Initializes a new instance of the <see cref="AddonCardGroupCountChip"/> class.
		/// </summary>
		/// <param name="children">The cards of the children of the group.</param>
		public AddonCardGroupCountChip(ImmutableList<AddonCardViewModel> children)
		{
			_children = children;

			foreach (var child in children)
			{
				child.PropertyChanged += Child_PropertyChanged;

				if (GetStateChange(child) is INotifyPropertyChanged notifier)
					notifier.PropertyChanged += State_PropertyChanged;
			}

			Refresh();
		}

		/// <inheritdoc/>
		public bool IsVisible => true;

		/// <inheritdoc/>
		public bool HasBorder => true;

		/// <inheritdoc/>
		public IBrush? Brush => null;

		/// <inheritdoc/>
		public double Opacity => 1;

		/// <inheritdoc/>
		public VisualIconKind? Icon => null;

		/// <inheritdoc/>
		public LocaleKeyBase? Label
		{
			get => _label;
			private set => SetProperty(ref _label, value);
		}

		/// <inheritdoc/>
		public LocaleKeyBase? ToolTip => null;

		/// <inheritdoc/>
		public object? Content => null;

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
			{
				foreach (var child in _children)
				{
					child.PropertyChanged -= Child_PropertyChanged;

					if (GetStateChange(child) is INotifyPropertyChanged notifier)
						notifier.PropertyChanged -= State_PropertyChanged;
				}
			}
		}

		private void Child_PropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName is nameof(AddonCardViewModel.IsVisible))
				Refresh();
		}

		private void State_PropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName is nameof(IAddonCardEnabledChange.IsEnabled) or nameof(IAddonCardEnabledHiddenChange.IsEnabled))
				Refresh();
		}

		private static IAddonCardChange? GetStateChange(AddonCardViewModel child) =>
			child.Changes.FirstOrDefault(change => change is IAddonCardEnabledChange or IAddonCardEnabledHiddenChange);

		private static bool IsEnabled(AddonCardViewModel child)
		{
			if (child.Changes.OfType<IAddonCardEnabledChange>().FirstOrDefault() is { } enabled)
				return enabled.IsEnabled;

			if (child.Changes.OfType<IAddonCardEnabledHiddenChange>().FirstOrDefault() is { } hidden)
				return hidden.IsEnabled;

			return true;
		}

		private void Refresh()
		{
			var total = _children.Count;
			var visible = _children.Count(child => child.IsVisible);
			var enabled = _children.Count(IsEnabled);

			Label = visible != total
				? Locale.GetFormattedKey("card.group.visible_count", visible.ToString(), total.ToString(), enabled.ToString())
				: Locale.GetFormattedKey("card.group.count", total.ToString(), enabled.ToString());
		}
	}
}
