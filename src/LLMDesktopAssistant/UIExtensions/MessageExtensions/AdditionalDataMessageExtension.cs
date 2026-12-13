using CommunityToolkit.Mvvm.Input;
using LLMDesktopAssistant.Controls.Dialogs;
using LLMDesktopAssistant.LLM.MVVM.Additional;
using LLMDesktopAssistant.LLM.MVVM.Messages;
using LLMDesktopAssistant.Localization;
using Material.Icons;

namespace LLMDesktopAssistant.UIExtensions.MessageExtensions
{
	/// <summary>
	/// The debug button: which additional data a message carries.
	/// </summary>
	/// <remarks>
	/// The full viewer is not written yet, and the dialog says so instead of hiding behind a grey button: the list of
	/// type names is what "what is attached to this message" is really asking.
	/// </remarks>
	[MessageExtension(Targets = MessageExtensionTargets.Both)]
	public class AdditionalDataMessageExtension : MessageExtension
	{
		/// <inheritdoc/>
		public override int Order => 64;

		private readonly MessageViewModelBase _message;

		/// <summary>
		/// Initializes a new instance of the <see cref="AdditionalDataMessageExtension"/> class.
		/// </summary>
		/// <param name="viewModel">The message the button belongs to.</param>
		public AdditionalDataMessageExtension(MessageViewModelBase viewModel)
		{
			_message = viewModel;

			Icon = MaterialIconKind.BugOutline;
			Tooltip = Locale.Get("prompt.audit.button.debug");
			Command = new AsyncRelayCommand(ShowAsync);
		}

		private async Task ShowAsync()
		{
			var typeNames = _message.Message.AdditionalData
				.Select(data => data.GetType().Name)
				.ToList();

			await DialogManager.ShowDialogAsync(new AdditionalDataDialogViewModel(typeNames));
		}
	}
}
