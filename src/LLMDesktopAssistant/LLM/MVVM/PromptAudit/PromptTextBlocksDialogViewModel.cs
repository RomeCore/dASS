using CommunityToolkit.Mvvm.Input;
using LLMDesktopAssistant.Controls.Dialogs;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.LLM.MVVM.PromptAudit
{
	/// <summary>
	/// A dialog that shows one or more pieces of prompt-state text, each with what it costs this turn.
	/// </summary>
	/// <remarks>
	/// The delta, stamp and notification buttons all open it: their payload is per-turn text, so there is nothing to
	/// break down - only the text and its estimate.
	/// </remarks>
	[ViewModelFor(typeof(PromptTextBlocksDialogView))]
	public sealed class PromptTextBlocksDialogViewModel : ViewModelBase
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="PromptTextBlocksDialogViewModel"/> class.
		/// </summary>
		/// <param name="title">The title of the dialog.</param>
		/// <param name="blocks">The texts to show, in order.</param>
		public PromptTextBlocksDialogViewModel(LocaleKeyBase title, IEnumerable<PromptTextBlockViewModel> blocks)
		{
			Title = title;
			Blocks.Reset(blocks);
			CloseCommand = new RelayCommand(() => DialogManager.CloseDialog());
		}

		/// <summary>
		/// Gets the title of the dialog.
		/// </summary>
		public LocaleKeyBase Title { get; }

		/// <summary>
		/// Gets the texts to show.
		/// </summary>
		public RangeObservableCollection<PromptTextBlockViewModel> Blocks { get; } = [];

		/// <summary>
		/// Gets the command that closes the dialog.
		/// </summary>
		public ICommand CloseCommand { get; }
	}
}
