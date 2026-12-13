using System.Collections.Specialized;
using CommunityToolkit.Mvvm.Input;
using LLMDesktopAssistant.Controls.Dialogs;
using LLMDesktopAssistant.LLM.MVVM.Messages;
using LLMDesktopAssistant.LLM.MVVM.PromptAudit;
using LLMDesktopAssistant.LLM.Services.Agents;
using LLMDesktopAssistant.LLM.Services.Prompting;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Prompting.Context;
using Material.Icons;

namespace LLMDesktopAssistant.UIExtensions.MessageExtensions.PromptAudit
{
	/// <summary>
	/// The anchor button: what the system prompt of this message's anchor costs, section by section.
	/// </summary>
	/// <remarks>
	/// The anchor can sit on a user message as well as an assistant one - a rebaseline pins it to the first raw
	/// message after the newest checkpoint - so the button targets both kinds.
	/// </remarks>
	[MessageExtension(Targets = MessageExtensionTargets.Both)]
	public class PromptAnchorMessageExtension : MessageExtension
	{
		/// <inheritdoc/>
		public override int Order => 60;

		private readonly MessageViewModelBase _message;
		private readonly PromptAuditService _audit;
		private readonly IAgentManagementService _agents;

		/// <summary>
		/// Initializes a new instance of the <see cref="PromptAnchorMessageExtension"/> class.
		/// </summary>
		/// <param name="viewModel">The message the button belongs to.</param>
		/// <param name="audit">The accounting engine.</param>
		/// <param name="agents">Resolves the agent the anchor belongs to.</param>
		public PromptAnchorMessageExtension(MessageViewModelBase viewModel, PromptAuditService audit,
			IAgentManagementService agents)
		{
			_message = viewModel;
			_audit = audit;
			_agents = agents;

			Icon = MaterialIconKind.Anchor;
			Tooltip = Locale.Get("prompt.audit.button.anchor");
			Command = new AsyncRelayCommand(ShowAsync);
			IsVisible = HasData();

			// The anchor is written after the message and its toolbar exist, so a snapshot taken here would keep the
			// button hidden for every message that had not been priced yet.
			_message.Message.AdditionalData.CollectionChanged += OnAdditionalDataChanged;
		}

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
				_message.Message.AdditionalData.CollectionChanged -= OnAdditionalDataChanged;
		}

		private bool HasData() => _message.Message.AdditionalData.Has<PromptStateAnchorMessageData>();

		private void OnAdditionalDataChanged(object? sender, NotifyCollectionChangedEventArgs e) => IsVisible = HasData();

		private async Task ShowAsync()
		{
			if (_message.Message.AdditionalData.TryGet<PromptStateAnchorMessageData>() is not { } anchor)
				return;

			var agent = _agents.TryGetAgentDescriptor(anchor.AgentId);
			await DialogManager.ShowDialogAsync(new PromptAnchorFootprintDialogViewModel(anchor, agent, _audit));
		}
	}
}
