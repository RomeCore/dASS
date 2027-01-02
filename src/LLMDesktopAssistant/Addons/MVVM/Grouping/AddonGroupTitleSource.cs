﻿using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Addons.MVVM.Grouping
{
	/// <summary>
	/// The title the group card of a single card is named with, as an observable value: a chip whose label
	/// repeats the title hides itself, so the card does not say what the group card already says.
	/// </summary>
	public class AddonGroupTitleSource : NotifyPropertyChanged
	{
		/// <summary>
		/// Gets or sets the title of the group the card sits in, or <see langword="null"/> while the card is
		/// not grouped.
		/// </summary>
		public LocaleKeyBase? Title
		{
			get;
			set => SetProperty(ref field, value);
		}
	}
}
