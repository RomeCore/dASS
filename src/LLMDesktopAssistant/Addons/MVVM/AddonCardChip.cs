﻿using System.ComponentModel;
using Avalonia.Media;
using LLMDesktopAssistant.Addons.MVVM.Grouping;
using LLMDesktopAssistant.Localization;
using Material.Icons;

namespace LLMDesktopAssistant.Addons.MVVM
{
	/// <inheritdoc cref="IAddonCardChip"/>
	/// <remarks>
	/// A chip whose label is the title of the group the card sits in hides itself: the group card already names
	/// the value, so the list would spell it twice. Nothing declares this - the label and the title are compared,
	/// so any mode and any chip take part without knowing about each other.
	/// </remarks>
	public class AddonCardChip : AddonCardElementBase, IAddonCardChip
	{
		private AddonGroupTitleSource? _groupTitle;

		/// <summary>
		/// Gets the title of the group the card sits in, or <see langword="null"/> when the card is not held by
		/// a grouped list. The factory of the card assigns it to every chip it builds.
		/// </summary>
		public AddonGroupTitleSource? GroupTitle
		{
			get => _groupTitle;
			set
			{
				if (_groupTitle == value)
					return;

				if (_groupTitle is not null)
					_groupTitle.PropertyChanged -= GroupTitle_PropertyChanged;

				_groupTitle = value;

				// The chip follows a mode switch, so it subscribes to the title rather than reading it once.
				if (_groupTitle is not null)
					_groupTitle.PropertyChanged += GroupTitle_PropertyChanged;

				RaisePropertyChanged(nameof(IsVisible));
			}
		}

		/// <inheritdoc/>
		public bool IsVisible => _groupTitle?.Title is not { } title
			|| !string.Equals(Label?.Key, title.Key, StringComparison.Ordinal);

		/// <inheritdoc/>
		public bool HasBorder { get; init; } = true;

		/// <inheritdoc/>
		public IBrush? Brush { get; init; }

		/// <inheritdoc/>
		public double Opacity { get; init; } = 1;

		/// <inheritdoc/>
		public VisualIconKind? Icon { get; init; }

		/// <inheritdoc/>
		public LocaleKeyBase? Label { get; init; }

		/// <inheritdoc/>
		public LocaleKeyBase? ToolTip { get; init; }

		/// <inheritdoc/>
		public object? Content { get; init; }

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing && _groupTitle is not null)
				_groupTitle.PropertyChanged -= GroupTitle_PropertyChanged;
		}

		private void GroupTitle_PropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == nameof(AddonGroupTitleSource.Title))
				RaisePropertyChanged(nameof(IsVisible));
		}
	}
}
