using System.ComponentModel;
using Avalonia.Input.Platform;
using CommunityToolkit.Mvvm.Input;
using LLMDesktopAssistant.Controls.Markdown;
using LLMDesktopAssistant.Controls.Markdown.CodeBlocks;
using LLMDesktopAssistant.Controls.Markdown.Selection;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.MVVM.Additional;
using LLMDesktopAssistant.LLM.MVVM.Settings;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Tools;
using LLMDesktopAssistant.Tools.Execution;
using LLMDesktopAssistant.Tools.Execution.Domain;
using Material.Icons;
using Microsoft.Extensions.DependencyInjection;

namespace LLMDesktopAssistant.LLM.MVVM.Messages
{
	[ViewModelFor(typeof(ToolCallView))]
	public class ToolCallViewModel : ViewModelBase
	{
		private readonly ChatMessage _message;
		private readonly Chat _chat;

		/// <summary>
		/// Every property the card reads. A change of the call re-raises the whole set instead of matching names
		/// one by one, so a property added to the call cannot silently stop reaching the view.
		/// </summary>
		private static readonly string[] _projectedProperties =
		[
			nameof(Status),
			nameof(Progress),
			nameof(MinProgress),
			nameof(MaxProgress),
			nameof(HasDeterminateProgress),
			nameof(StatusTitle),
			nameof(ExpectedBehaviour),
			nameof(BehaviourFlags),
			nameof(Visual),
			nameof(HeroIcon),
			nameof(IsWaiting),
			nameof(IsErrorState),
			nameof(IsNormalCard),
			nameof(IsChipWarning),
			nameof(IsChipDanger),
			nameof(IsSummaryError),
			nameof(IsSummaryTertiary),
			nameof(InProgress),
			nameof(CanCancel),
			nameof(CanSkipSynchronizationWait),
			nameof(HasArguments),
			nameof(HasResult),
			nameof(HasStatusTitle),
			nameof(HasTransientActions)
		];

		private IChatToolCallService? _toolCallService;

		private VisualIconKind? _toolIcon;
		private bool _toolIconResolved;

		private IChatToolCallService ToolCallService =>
			_toolCallService ??= _chat.Services.GetRequiredService<IChatToolCallService>();

		/// <summary>
		/// The call this card presents. The card reads it directly: the view model projects it, it does not
		/// copy it.
		/// </summary>
		public ToolCall ToolCall { get; }

		public string ToolName { get; }

		public LocaleKeyBase ToolTitle { get; }

		public string ToolCallId { get; }

		/// <summary>
		/// The additional data of the tool call (chips + everything else). Always created.
		/// </summary>
		public AdditionalChatDataCollectionViewModel AdditionalData { get; }

		private MessageAlignment _alignment = MessageAlignment.Left;
		/// <summary>
		/// Gets the alignment of the tool call, derived from the role of the message that contains it.
		/// Set by <see cref="ToolCallListViewModel"/>; forwarded to the tool call's own additional data.
		/// </summary>
		public MessageAlignment Alignment
		{
			get => _alignment;
			set
			{
				_alignment = value;
				AdditionalData.Alignment = value;
			}
		}

		private ToolCallFlyoutViewModel? _flyout;
		/// <summary>
		/// Gets the lazily-created view model backing the tool call flyout.
		/// </summary>
		public ToolCallFlyoutViewModel Flyout => _flyout ??= new ToolCallFlyoutViewModel(this);

		private IMarkdownSelectionProcessorsProvider? _selectionProcessorsProvider;
		/// <summary>
		/// Gets the actions the markdown selection toolbar offers for this tool call's content.
		/// </summary>
		public IMarkdownSelectionProcessorsProvider SelectionProcessorsProvider =>
			_selectionProcessorsProvider ??= MarkdownSelectionProcessorProviders.Resolve(
				_chat.Services, MarkdownExtensionScope.ToolCall);

		private IReadOnlyList<ICodeBlockPreviewProvider>? _codeBlockPreviewProviders;
		/// <summary>
		/// Gets the preview tabs the code blocks of this tool call offer, resolved for the tool call surface.
		/// </summary>
		public IReadOnlyList<ICodeBlockPreviewProvider> CodeBlockPreviewProviders =>
			_codeBlockPreviewProviders ??= MarkdownExtensionProviders.Resolve<ICodeBlockPreviewProvider>(
				_chat.Services, MarkdownExtensionScope.ToolCall);

		private IReadOnlyList<IMarkdownCodeBlockActionProvider>? _codeBlockActionProviders;
		/// <summary>
		/// Gets the buttons the code blocks of this tool call offer (copy, save, ...), resolved for the tool call surface.
		/// </summary>
		public IReadOnlyList<IMarkdownCodeBlockActionProvider> CodeBlockActionProviders =>
			_codeBlockActionProviders ??= MarkdownExtensionProviders.Resolve<IMarkdownCodeBlockActionProvider>(
				_chat.Services, MarkdownExtensionScope.ToolCall);

		/// <summary>
		/// Gets the status of the call.
		/// </summary>
		public ToolStatus Status => ToolCall.Status;

		/// <summary>
		/// Gets the progress of the call, or <see langword="null"/> for an indeterminate one.
		/// </summary>
		public double? Progress => ToolCall.Progress;

		/// <summary>
		/// Gets the minimum of the progress range.
		/// </summary>
		public double MinProgress => ToolCall.MinProgress;

		/// <summary>
		/// Gets the maximum of the progress range.
		/// </summary>
		public double MaxProgress => ToolCall.MaxProgress;

		/// <summary>
		/// Gets whether the call reports a progress value, so the card draws the determinate line.
		/// </summary>
		public bool HasDeterminateProgress => ToolCall.Progress is not null;

		/// <summary>
		/// Gets the author's summary line of the call, or <see langword="null"/>.
		/// </summary>
		public string? StatusTitle => ToolCall.StatusTitle;

		/// <summary>
		/// Gets the behaviours the tool declares, or <see langword="null"/>.
		/// </summary>
		public ToolBehaviour? ExpectedBehaviour => ToolCall.ExpectedBehaviour;

		/// <summary>
		/// Gets the list of behaviour flags with icons for display.
		/// </summary>
		public ImmutableList<ToolBehaviourFlagInfo> BehaviourFlags =>
			ExpectedBehaviour is { } behaviour ? ToolBehaviourFlagInfo.CreateForFlags(behaviour) : [];

		/// <summary>
		/// Gets the look of the current state: the badge glyph, the tones and the state chip.
		/// </summary>
		public ToolStatusVisual Visual => ToolStatusVisual.For(Status, ToolCall.PolicyReason?.Source);

		/// <summary>
		/// Gets the glyph the card shows: what the tool reports about itself, then the tool's own addon icon,
		/// then a plain tool.
		/// </summary>
		public VisualIconKind HeroIcon =>
			ToolCall.StatusIcon ?? ResolveToolIcon() ?? (VisualIconKind)MaterialIconKind.Wrench;

		/// <summary>
		/// Gets whether the call is executing.
		/// </summary>
		public bool InProgress => Status is ToolStatus.PreExecuting or ToolStatus.Executing;

		/// <summary>
		/// Gets whether the call is waiting for a decision.
		/// </summary>
		public bool IsWaiting => Status is ToolStatus.WaitingForApproval;

		/// <summary>
		/// Gets whether the call ended with an error.
		/// </summary>
		public bool IsErrorState => Status is ToolStatus.Error;

		/// <summary>
		/// Gets whether the card shows the neutral frame instead of the waiting or error one.
		/// </summary>
		public bool IsNormalCard => !IsWaiting && !IsErrorState;

		/// <summary>
		/// Gets whether the state chip asks for a decision.
		/// </summary>
		public bool IsChipWarning => Visual.Chip is ToolStateChipTone.Warning;

		/// <summary>
		/// Gets whether the state chip reports a refusal the user made.
		/// </summary>
		public bool IsChipDanger => Visual.Chip is ToolStateChipTone.Danger;

		/// <summary>
		/// Gets whether the summary line is a failure the reader has to notice.
		/// </summary>
		public bool IsSummaryError => Visual.Summary is ToolTextTone.Error;

		/// <summary>
		/// Gets whether the summary line belongs to a finished call whose state no longer matters.
		/// </summary>
		public bool IsSummaryTertiary => Visual.Summary is ToolTextTone.Tertiary;

		/// <summary>
		/// Gets whether the header has a status line under the title.
		/// </summary>
		public bool HasStatusTitle => !string.IsNullOrWhiteSpace(StatusTitle);

		/// <summary>
		/// Gets whether any action of the transient cluster is available: without one the hairline before the
		/// stable cluster would divide nothing.
		/// </summary>
		public bool HasTransientActions => CanCancel || CanSkipSynchronizationWait;

		/// <summary>
		/// Gets whether there are arguments to copy.
		/// </summary>
		public bool HasArguments => !string.IsNullOrWhiteSpace(ToolCall.Arguments);

		/// <summary>
		/// Gets whether there is a result to copy.
		/// </summary>
		public bool HasResult => !string.IsNullOrWhiteSpace(ToolCall.ResultContent);

		private bool _isCollapsed = true;
		/// <summary>
		/// Gets or sets whether the body is collapsed. Collapsing hides the body only: the header, the status
		/// and the decisions stay visible.
		/// </summary>
		public bool IsCollapsed
		{
			get => _isCollapsed;
			private set => SetProperty(ref _isCollapsed, value);
		}

		/// <summary>
		/// Gets the command that shows or hides the body.
		/// </summary>
		public IRelayCommand ToggleCollapseCommand { get; }

		private ToolConsentViewModel? _consent;
		/// <summary>
		/// Gets the consent footer of the pending confirmation, or <see langword="null"/>.
		/// </summary>
		public ToolConsentViewModel? Consent
		{
			get => _consent;
			private set
			{
				if (SetProperty(ref _consent, value))
					RaisePropertyChanged(nameof(HasConsent));
			}
		}

		/// <summary>
		/// Gets whether the consent footer is available.
		/// </summary>
		public bool HasConsent => _consent is not null;

		/// <summary>
		/// Gets the countdown of the advisor's timed stages, shared by the band and the consent footer.
		/// </summary>
		public AdvisorCountdown AdvisorCountdown { get; }

		/// <summary>
		/// Gets the advisor band of the call.
		/// </summary>
		public ToolAdvisorStripViewModel AdvisorStrip { get; }

		/// <summary>
		/// Whether the call can be cancelled right now: it is not finished and its own cancellation source is live.
		/// A pure function of the call's state, like <see cref="InProgress"/>; the inline cancel button binds to it.
		/// </summary>
		public bool CanCancel =>
			!ToolCall.Status.IsTerminal() && ToolCall.CancellationTokenSource is { IsCancellationRequested: false };

		/// <summary>
		/// Whether the call is queued behind another one and the user can release it from the wait. A pure
		/// function of the call's state, like <see cref="CanCancel"/>.
		/// </summary>
		public bool CanSkipSynchronizationWait => ToolCall.SynchronizationWait is { IsCancellationRequested: false };

		private bool _canRestart;
		/// <summary>
		/// Whether the call can be re-run in place: it is finished and its tool still exists in the chat. Unlike
		/// <see cref="CanCancel"/> this is not a function of the call alone - the tool has to be looked up in the
		/// chat's tools - so it is refreshed when the call's status or cancellation source changes, not on every read.
		/// </summary>
		public bool CanRestart
		{
			get => _canRestart;
			private set => SetProperty(ref _canRestart, value);
		}

		/// <summary>
		/// Gets the command that cancels this call alone.
		/// </summary>
		public ICommand CancelCommand { get; }

		/// <summary>
		/// Gets the command that re-runs this finished call in place.
		/// </summary>
		public ICommand RestartCommand { get; }

		/// <summary>
		/// Gets the command that releases this call from the synchronization queue.
		/// </summary>
		public ICommand SkipSynchronizationWaitCommand { get; }

		/// <summary>
		/// Gets the command that copies the arguments of the call.
		/// </summary>
		public ICommand CopyArgumentsCommand { get; }

		/// <summary>
		/// Gets the command that copies the result of the call.
		/// </summary>
		public ICommand CopyResultCommand { get; }

		public ToolCallViewModel(ToolCall toolCall, ChatMessage message, Chat chat)
		{
			ToolCall = toolCall;
			_message = message;
			_chat = chat;

			ToolName = toolCall.ToolName;
			ToolTitle = toolCall.Title ?? new ConstLocaleKey(toolCall.ToolName);
			ToolCallId = toolCall.ToolCallId;

			AdditionalData = new AdditionalChatDataCollectionViewModel(toolCall.AdditionalData);

			AdvisorCountdown = new AdvisorCountdown(toolCall);
			AdvisorStrip = new ToolAdvisorStripViewModel(toolCall, AdvisorCountdown);
			ToggleCollapseCommand = new RelayCommand(() => IsCollapsed = !IsCollapsed);
			CancelCommand = new RelayCommand(Cancel);
			RestartCommand = new AsyncRelayCommand(RestartRunAsync);
			SkipSynchronizationWaitCommand = new RelayCommand(SkipSynchronizationWait);
			CopyArgumentsCommand = new RelayCommand(CopyArguments);
			CopyResultCommand = new RelayCommand(CopyResult);

			ToolCall.PropertyChanged += OnToolCallPropertyChanged;

			RefreshRestartAvailability();
		}

		/// <summary>
		/// Re-reads every projected property after one change of the call, and runs the side effects that are
		/// not property notifications at all: the collapse rule and the consent footer.
		/// </summary>
		/// <param name="sender">The call.</param>
		/// <param name="e">The changed property.</param>
		private void OnToolCallPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			InvokeUI(() =>
			{
				if (e.PropertyName is nameof(ToolCall.Status))
				{
					// Cards start folded; a running or pending decision keeps the body open until the call ends.
					IsCollapsed = ToolCall.Status is ToolStatus.Pending or ToolStatus.Success
						or ToolStatus.Cancelled or ToolStatus.ExecutionInterrupted;
					RefreshConsent();
					RefreshRestartAvailability();
				}
				else if (e.PropertyName is nameof(ToolCall.UserConfirmationSource))
				{
					// The bar is built once the channel exists, so it sees the advisor session already.
					RefreshConsent();
				}
				else if (e.PropertyName is nameof(ToolCall.CancellationTokenSource))
				{
					RefreshRestartAvailability();
				}

				foreach (var name in _projectedProperties)
					RaisePropertyChanged(name);
			});
		}

		/// <summary>
		/// Creates the consent footer when the call starts waiting and drops it when the decision is made.
		/// </summary>
		private void RefreshConsent()
		{
			if (Status is ToolStatus.WaitingForApproval && ToolCall.ExecutionContext is not null)
			{
				Consent ??= new ToolConsentViewModel(ToolCall, AdvisorCountdown);
				return;
			}

			Consent?.Dispose();
			Consent = null;
		}

		/// <summary>
		/// Re-reads whether the call can be re-run. It is the only one of the two actions whose answer is not a
		/// property of the call: a restart needs the tool, and the tool lives in the chat's set.
		/// </summary>
		private void RefreshRestartAvailability() => CanRestart = ToolCallService.CanRestart(ToolCall);

		/// <summary>
		/// Resolves the addon icon of the tool behind the call, once per card: the call itself only carries the
		/// icon the tool sets for its own current state.
		/// </summary>
		private VisualIconKind? ResolveToolIcon()
		{
			if (!_toolIconResolved)
			{
				_toolIcon = ToolCallService.GetToolIcon(ToolCall);
				_toolIconResolved = true;
			}

			return _toolIcon;
		}

		/// <summary>
		/// Releases this call from the synchronization queue: it runs at once without claiming any key. The
		/// ordering guarantee is dropped for this call alone, which is exactly what the user chose.
		/// </summary>
		private void SkipSynchronizationWait()
		{
			ToolCall.SynchronizationWait?.Cancel();
			RaisePropertyChanged(nameof(CanSkipSynchronizationWait));
		}

		/// <summary>
		/// Cancels this call alone. The service ignores the request for a call that is already finished, and the
		/// cancellation state is re-read at once so the button does not stay behind a request already sent.
		/// </summary>
		private void Cancel()
		{
			ToolCallService.Cancel(ToolCall);
			RaisePropertyChanged(nameof(CanCancel));
		}

		/// <summary>
		/// Copies the arguments of the call as the model wrote them.
		/// </summary>
		private void CopyArguments()
		{
			if (HasArguments)
				_ = App.MainTopLevel.Clipboard?.SetTextAsync(ToolCall.Arguments);
		}

		/// <summary>
		/// Copies the result of the call.
		/// </summary>
		private void CopyResult()
		{
			if (HasResult)
				_ = App.MainTopLevel.Clipboard?.SetTextAsync(ToolCall.ResultContent);
		}

		/// <summary>
		/// Re-runs the finished call in place. Nothing follows: the call is rewritten, and the next model request
		/// picks the new result up through the prompt.
		/// </summary>
		private async Task RestartRunAsync()
		{
			if (!CanRestart)
				return;

			await ToolCallService.RestartAsync(_message, ToolCall, CancellationToken.None);
		}

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
			{
				ToolCall.PropertyChanged -= OnToolCallPropertyChanged;

				_flyout?.Dispose();
				_flyout = null;
				Consent?.Dispose();
				Consent = null;
				AdvisorCountdown.Dispose();
				AdvisorStrip.Dispose();
				AdditionalData.Dispose();
			}
		}
	}
}
