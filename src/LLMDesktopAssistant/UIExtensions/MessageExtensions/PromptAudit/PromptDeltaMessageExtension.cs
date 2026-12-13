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
	/// The delta button: the prompt-state announcements this message carried, and what each costs this turn.
	/// </summary>
	/// <remarks>
	/// Deltas are written onto the pending assistant message before it is sent, so an ordinary user message never
	/// carries one.
	/// </remarks>
	[MessageExtension(Targets = MessageExtensionTargets.Assistant)]
	public class PromptDeltaMessageExtension : MessageExtension
	{
		/// <inheritdoc/>
		public override int Order => 61;

		private readonly MessageViewModelBase _message;

		/// <summary>
		/// Initializes a new instance of the <see cref="PromptDeltaMessageExtension"/> class.
		/// </summary>
		/// <param name="viewModel">The message the button belongs to.</param>
		public PromptDeltaMessageExtension(MessageViewModelBase viewModel)
		{
			_message = viewModel;

			Icon = MaterialIconKind.Delta;
			Tooltip = Locale.Get("prompt.audit.button.deltas");
			Command = new AsyncRelayCommand(ShowAsync);
			IsVisible = HasData();

			// Deltas are written onto the pending message, after this button was created.
			_message.Message.AdditionalData.CollectionChanged += OnAdditionalDataChanged;
		}

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
				_message.Message.AdditionalData.CollectionChanged -= OnAdditionalDataChanged;
		}

		private bool HasData() => _message.Message.AdditionalData.Has<PromptStateDeltaMessageData>();

		private void OnAdditionalDataChanged(object? sender, NotifyCollectionChangedEventArgs e) => IsVisible = HasData();

		private async Task ShowAsync()
		{
			var blocks = _message.Message.AdditionalData.GetAll<PromptStateDeltaMessageData>()
				.Select(data => new PromptTextBlockViewModel(
					Locale.Format("prompt.audit.block.anchor", data.AnchorId),
					data.Snapshot))
				.ToList();

			if (blocks.Count == 0)
				return;

			await DialogManager.ShowDialogAsync(new PromptTextBlocksDialogViewModel(
				Locale.GetKey("prompt.audit.dialog.deltas"), blocks));
		}
	}
}
