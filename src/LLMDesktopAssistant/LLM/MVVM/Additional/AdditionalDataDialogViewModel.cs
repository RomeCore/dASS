using CommunityToolkit.Mvvm.Input;
using LLMDesktopAssistant.Controls.Dialogs;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.LLM.MVVM.Additional
{
	/// <summary>
	/// The debug dialog of a message: which additional data it carries, and what is not shown yet.
	/// </summary>
	/// <remarks>
	/// A grey button with no explanation reads as a defect, so the button exists and says what it can and cannot do:
	/// the list of types is what the question "what is attached to this message" is really asking.
	/// </remarks>
	[ViewModelFor(typeof(AdditionalDataDialogView))]
	public sealed class AdditionalDataDialogViewModel : ViewModelBase
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="AdditionalDataDialogViewModel"/> class.
		/// </summary>
		/// <param name="typeNames">The additional-data types the message carries.</param>
		public AdditionalDataDialogViewModel(IEnumerable<string> typeNames)
		{
			Types.Reset(typeNames);
			CloseCommand = new RelayCommand(() => DialogManager.CloseDialog());
		}

		/// <summary>
		/// Gets the title of the dialog.
		/// </summary>
		public LocaleKeyBase Title { get; } = Locale.GetKey("prompt.audit.dialog.debug");

		/// <summary>
		/// Gets the additional-data types the message carries.
		/// </summary>
		public RangeObservableCollection<string> Types { get; } = [];

		/// <summary>
		/// Gets the command that closes the dialog.
		/// </summary>
		public ICommand CloseCommand { get; }
	}
}
