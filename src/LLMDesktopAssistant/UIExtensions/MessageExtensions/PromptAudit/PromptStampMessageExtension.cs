using System.Collections.Specialized;
using CommunityToolkit.Mvvm.Input;
using LLMDesktopAssistant.Controls.Dialogs;
using LLMDesktopAssistant.LLM.MVVM.Messages;
using LLMDesktopAssistant.LLM.MVVM.PromptAudit;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Prompting.Context;
using Material.Icons;

namespace LLMDesktopAssistant.UIExtensions.MessageExtensions.PromptAudit
{
	/// <summary>
	/// The stamp button: the supersede texts this message carried, each with its own estimate.
	/// </summary>
	/// <remarks>
	/// A message holds no shared snapshot for its stamps: every <see cref="PromptSupersedeStampBase"/> keeps its own
	/// text, so the dialog lists them one by one.
	/// </remarks>
	[MessageExtension(Targets = MessageExtensionTargets.Assistant)]
	public class PromptStampMessageExtension : MessageExtension
	{
		/// <inheritdoc/>
		public override int Order => 62;

		private readonly MessageViewModelBase _message;

		/// <summary>
		/// Initializes a new instance of the <see cref="PromptStampMessageExtension"/> class.
		/// </summary>
		/// <param name="viewModel">The message the button belongs to.</param>
		public PromptStampMessageExtension(MessageViewModelBase viewModel)
		{
			_message = viewModel;

			Icon = MaterialIconKind.BookmarkOutline;
			Tooltip = Locale.Get("prompt.audit.button.stamps");
			Command = new AsyncRelayCommand(ShowAsync);
			IsVisible = HasData();

			// Stamps are written onto the pending message, after this button was created.
			_message.Message.AdditionalData.CollectionChanged += OnAdditionalDataChanged;
		}

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
				_message.Message.AdditionalData.CollectionChanged -= OnAdditionalDataChanged;
		}

		private bool HasData() => _message.Message.AdditionalData.Has<PromptSupersedeStampMessageData>();

		private void OnAdditionalDataChanged(object? sender, NotifyCollectionChangedEventArgs e) => IsVisible = HasData();

		private async Task ShowAsync()
		{
			var stampData = _message.Message.AdditionalData.TryGet<PromptSupersedeStampMessageData>();
			if (stampData is null)
				return;

			var blocks = stampData.Stamps
				.Select(stamp => new PromptTextBlockViewModel(stamp.Discriminator, stamp.Snapshot))
				.ToList();

			await DialogManager.ShowDialogAsync(new PromptTextBlocksDialogViewModel(
				Locale.GetKey("prompt.audit.dialog.stamps"), blocks));
		}
	}
}
