using System.Collections.Specialized;
using CommunityToolkit.Mvvm.Input;
using LLMDesktopAssistant.Controls.Dialogs;
using LLMDesktopAssistant.LLM.MVVM.Messages;
using LLMDesktopAssistant.LLM.MVVM.PromptAudit;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Prompting.Context.Notifications;
using Material.Icons;

namespace LLMDesktopAssistant.UIExtensions.MessageExtensions.PromptAudit
{
	/// <summary>
	/// The notification button: the notifications the agent saw when this message was created.
	/// </summary>
	[MessageExtension(Targets = MessageExtensionTargets.Assistant)]
	public class PromptNotificationMessageExtension : MessageExtension
	{
		/// <inheritdoc/>
		public override int Order => 63;

		private readonly MessageViewModelBase _message;

		/// <summary>
		/// Initializes a new instance of the <see cref="PromptNotificationMessageExtension"/> class.
		/// </summary>
		/// <param name="viewModel">The message the button belongs to.</param>
		public PromptNotificationMessageExtension(MessageViewModelBase viewModel)
		{
			_message = viewModel;

			Icon = MaterialIconKind.BellOutline;
			Tooltip = Locale.Get("prompt.audit.button.notifications");
			Command = new AsyncRelayCommand(ShowAsync);
			IsVisible = HasData();

			// Notifications are attached when the pending message is created, which may be after this button.
			_message.Message.AdditionalData.CollectionChanged += OnAdditionalDataChanged;
		}

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
				_message.Message.AdditionalData.CollectionChanged -= OnAdditionalDataChanged;
		}

		private bool HasData() => _message.Message.AdditionalData.Has<PromptNotificationMessageData>();

		private void OnAdditionalDataChanged(object? sender, NotifyCollectionChangedEventArgs e) => IsVisible = HasData();

		private async Task ShowAsync()
		{
			if (_message.Message.AdditionalData.TryGet<PromptNotificationMessageData>() is not { } data)
				return;

			await DialogManager.ShowDialogAsync(new PromptTextBlocksDialogViewModel(
				Locale.GetKey("prompt.audit.dialog.notifications"),
				[new PromptTextBlockViewModel(Locale.Get("prompt.audit.block.notifications"), data.Snapshot)]));
		}
	}
}
