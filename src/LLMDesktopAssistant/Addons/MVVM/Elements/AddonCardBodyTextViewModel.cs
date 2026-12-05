namespace LLMDesktopAssistant.Addons.MVVM.Elements
{
	/// <summary>
	/// The view model of a block of monospaced text shown inside a card: the body of an addon,
	/// the argument schema of a tool and so on.
	/// </summary>
	[ViewModelFor(typeof(AddonCardBodyTextView))]
	public sealed class AddonCardBodyTextViewModel : NotifyPropertyChanged
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="AddonCardBodyTextViewModel"/> class.
		/// </summary>
		/// <param name="text">The text to show.</param>
		public AddonCardBodyTextViewModel(string text)
		{
			Text = text;
		}

		/// <summary>
		/// Gets or sets the text to show. A block whose content is produced by the world rather than by the
		/// addon file updates it in place instead of rebuilding the card.
		/// </summary>
		public string Text
		{
			get;
			set => SetProperty(ref field, value);
		}
	}
}
