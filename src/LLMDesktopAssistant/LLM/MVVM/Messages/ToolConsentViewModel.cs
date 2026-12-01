using System.Collections.Immutable;
using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.Input;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Tools;
using LLMDesktopAssistant.Tools.Consents;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Services;
using LLMDesktopAssistant.Utils;
using Material.Icons;

namespace LLMDesktopAssistant.LLM.MVVM.Messages
{
	/// <summary>
	/// The footer of a chat tool call: the four decisions, the note for the model, the memorization and the
	/// inline argument editor.
	/// </summary>
	/// <remarks>
	/// It is built from the call itself and from the invocation context the pipeline published on it: the
	/// effective arguments the editor starts from, the recomputation its preview triggers, the tool's veto and
	/// the sink that resolves the decision all live there. The advisor's two countdowns are also drawn here,
	/// as the top edge of the button that owns the action: the ask button while the lead delay runs, the
	/// decide button while the settle delay runs.
	/// </remarks>
	public sealed class ToolConsentViewModel : ViewModelBase
	{
		private readonly IToolExecutionContext? _context;

		/// <summary>
		/// The edit the user applied but has not submitted with a decision yet, or <see langword="null"/>.
		/// </summary>
		private JsonObject? _pendingArguments;

		private string? _veto;
		private bool _isEditorOpen;
		private string _argumentsText = string.Empty;
		private bool _persistArguments = true;
		private string? _editorError;
		private ToolMemorizationOption _selectedMemorization;

		/// <summary>
		/// Initializes the footer for one pending confirmation.
		/// </summary>
		/// <param name="call">The chat tool call awaiting the decision.</param>
		/// <param name="countdown">The countdown of the same call, shared with the advisor band.</param>
		public ToolConsentViewModel(ToolCall call, AdvisorCountdown countdown)
		{
			Call = call;
			Countdown = countdown;
			_context = call.ExecutionContext;

			_selectedMemorization = MemorizationOptions[0];

			ApproveCommand = new RelayCommand(() => Resolve(approved: true));
			RejectCommand = new RelayCommand(() => Resolve(approved: false));
			AskAdvisorCommand = new AsyncRelayCommand(AskAdvisorAsync);
			DecideForMeCommand = new AsyncRelayCommand(DecideForMeAsync);
			CancelAdvisorCommand = new RelayCommand(() => _context?.AdvisorSession?.Cancel());
			ToggleEditorCommand = new RelayCommand(ToggleEditor);
			ApplyArgumentsCommand = new AsyncRelayCommand(ApplyArgumentsAsync);
			CancelEditorCommand = new RelayCommand(CloseEditor);

			call.PropertyChanged += OnCallPropertyChanged;
			call.Advisor.PropertyChanged += OnAdvisorPropertyChanged;
		}

		/// <summary>
		/// The chat tool call awaiting the decision.
		/// </summary>
		public ToolCall Call { get; }

		/// <summary>
		/// Gets the countdown of the call, drawn as the bar of the button that owns the running stage.
		/// </summary>
		public AdvisorCountdown Countdown { get; }

		/// <summary>
		/// Gets the memorization options of a decision.
		/// </summary>
		public ImmutableList<ToolMemorizationOption> MemorizationOptions { get; } = ToolMemorizationOptions.Create();

		/// <summary>
		/// Gets the preset notes offered next to the free-form one.
		/// </summary>
		public ImmutableList<string> NoteOptions { get; } =
		[
			LocalizationManager.LocalizeStatic("tool.call.note.wait"),
			LocalizationManager.LocalizeStatic("tool.call.note.try_another_tool")
		];

		/// <summary>
		/// Gets or sets the memorization the decision is remembered for.
		/// </summary>
		public ToolMemorizationOption SelectedMemorization
		{
			get => _selectedMemorization;
			set => SetProperty(ref _selectedMemorization, value);
		}

		/// <summary>
		/// Gets the reason the tool vetoed the last approval, or <see langword="null"/>.
		/// </summary>
		public string? Veto
		{
			get => _veto;
			private set
			{
				if (SetProperty(ref _veto, value))
					RaisePropertyChanged(nameof(HasVeto));
			}
		}

		/// <summary>
		/// Gets whether the tool vetoed the last approval.
		/// </summary>
		public bool HasVeto => !string.IsNullOrWhiteSpace(_veto);

		/// <summary>
		/// Gets whether the ask button can be used: the advisor has a session and is neither analysing nor
		/// about to apply a verdict. During the lead delay it is the skip.
		/// </summary>
		public bool CanAsk => Call.Advisor.State is not (ToolAdvisorState.Unavailable
			or ToolAdvisorState.Analysing or ToolAdvisorState.Settling);

		/// <summary>
		/// Gets the glyph of the ask button: the skip while the automatic start is scheduled.
		/// </summary>
		public VisualIconKind AskIcon =>
			Call.Advisor.State is ToolAdvisorState.Scheduled ? MaterialIconKind.FastForward : MaterialIconKind.Robot;

		/// <summary>
		/// Gets whether the ask button draws the lead-delay bar along its top edge.
		/// </summary>
		public bool ShowAskProgress => Call.Advisor.State is ToolAdvisorState.Scheduled;

		/// <summary>
		/// Gets whether the decide button draws the settle-delay bar along its top edge.
		/// </summary>
		public bool ShowGavelProgress => Call.Advisor.State is ToolAdvisorState.Settling;

		/// <summary>
		/// Gets whether the decide button wears the accent: it has a verdict to apply.
		/// </summary>
		public bool IsGavelAccent => Call.AdvisorVerdict is not null;

		/// <summary>
		/// Gets whether the decide button can be used: it applies an available verdict, or asks the advisor
		/// to decide when there is none and nothing is running.
		/// </summary>
		public bool CanDecide => Call.AdvisorVerdict switch
		{
			{ Decision: ToolPolicyDecision.Ask } => false,
			{ } => Call.Advisor.State is ToolAdvisorState.Settling or ToolAdvisorState.Answered,
			null => Call.Advisor.State is ToolAdvisorState.Available or ToolAdvisorState.Failed
		};

		/// <summary>
		/// Gets whether there is a run to stop: a scheduled start, an analysis or a settle delay.
		/// </summary>
		public bool CanCancelAdvisor =>
			Call.Advisor.State is ToolAdvisorState.Scheduled or ToolAdvisorState.Analysing
				or ToolAdvisorState.Settling
			&& _context?.AdvisorSession is not null;

		/// <summary>
		/// Gets the tooltip of the ask button, which changes with what the button does in this stage.
		/// </summary>
		public LocaleKeyBase AskTooltip => Call.Advisor.State switch
		{
			ToolAdvisorState.Scheduled => Locale.GetKey("tool.advisor.action.start_now"),
			ToolAdvisorState.Analysing => Locale.GetKey("tool.advisor.action.busy"),
			_ => Locale.GetKey("tool.advisor.action.ask")
		};

		/// <summary>
		/// Gets the tooltip of the decide button: apply, decide, or why it cannot.
		/// </summary>
		public LocaleKeyBase DecideTooltip => Call.AdvisorVerdict switch
		{
			{ Decision: ToolPolicyDecision.Ask } => Locale.GetKey("tool.advisor.action.decide.escalated"),
			{ } => Locale.GetKey("tool.advisor.action.apply"),
			null => Locale.GetKey("tool.advisor.action.decide")
		};

		/// <summary>
		/// Gets or sets whether the inline argument editor is open.
		/// </summary>
		public bool IsEditorOpen
		{
			get => _isEditorOpen;
			private set => SetProperty(ref _isEditorOpen, value);
		}

		/// <summary>
		/// Gets or sets the argument set being edited, as JSON.
		/// </summary>
		public string ArgumentsText
		{
			get => _argumentsText;
			set => SetProperty(ref _argumentsText, value);
		}

		/// <summary>
		/// Gets or sets whether the applied edit replaces the model's intent. It travels in the approval result
		/// and decides which channel the confirmation stage uses.
		/// </summary>
		public bool PersistArguments
		{
			get => _persistArguments;
			set => SetProperty(ref _persistArguments, value);
		}

		/// <summary>
		/// Gets the reason the last applied edit was refused, or <see langword="null"/>.
		/// </summary>
		public string? EditorError
		{
			get => _editorError;
			private set
			{
				if (SetProperty(ref _editorError, value))
					RaisePropertyChanged(nameof(HasEditorError));
			}
		}

		/// <summary>
		/// Gets whether the editor has an error to show.
		/// </summary>
		public bool HasEditorError => !string.IsNullOrWhiteSpace(_editorError);

		/// <summary>
		/// Gets the command that approves the call.
		/// </summary>
		public IRelayCommand ApproveCommand { get; }

		/// <summary>
		/// Gets the command that rejects the call.
		/// </summary>
		public IRelayCommand RejectCommand { get; }

		/// <summary>
		/// Gets the command that asks the advisor, or skips the lead delay while the start is scheduled.
		/// </summary>
		public IRelayCommand AskAdvisorCommand { get; }

		/// <summary>
		/// Gets the command that applies the advisor's verdict, or lets the advisor decide when there is none.
		/// </summary>
		public IRelayCommand DecideForMeCommand { get; }

		/// <summary>
		/// Gets the command that stops the running advisor: the delay, the analysis or the settle.
		/// </summary>
		public IRelayCommand CancelAdvisorCommand { get; }

		/// <summary>
		/// Gets the command that opens or closes the inline argument editor.
		/// </summary>
		public IRelayCommand ToggleEditorCommand { get; }

		/// <summary>
		/// Gets the command that applies the edited arguments and rebuilds the card.
		/// </summary>
		public IRelayCommand ApplyArgumentsCommand { get; }

		/// <summary>
		/// Gets the command that discards the edit and closes the editor.
		/// </summary>
		public IRelayCommand CancelEditorCommand { get; }

		/// <summary>
		/// Resolves the pending confirmation with the user's decision.
		/// </summary>
		/// <param name="approved">Whether the call is approved.</param>
		private void Resolve(bool approved)
		{
			// The tool's veto is consulted before anything is resolved: a reason means "not yet".
			if (Call.DecisionValidator?.Invoke() is { } veto)
			{
				Veto = veto;
				return;
			}

			Veto = null;

			var result = new ToolApprovalResult
			{
				Approved = approved,
				Memorization = SelectedMemorization.Memorization,
				EditedArguments = _pendingArguments,
				OverrideModelIntent = _pendingArguments is not null && PersistArguments
			};

			Call.UserConfirmationSource?.TrySetResult(result);
		}

		/// <summary>
		/// Asks the advisor, unless the automatic start is only waiting out its delay: then the press skips
		/// the wait instead of asking twice.
		/// </summary>
		private Task AskAdvisorAsync()
		{
			if (Call.Advisor.State is ToolAdvisorState.Scheduled)
			{
				_context?.AdvisorSession?.StartNow();
				return Task.CompletedTask;
			}

			return RequestAdvisorAsync(ToolAdvisorRequest.Advise);
		}

		/// <summary>
		/// Applies the verdict the advisor already produced, or asks it to decide when it has none.
		/// </summary>
		private Task DecideForMeAsync()
		{
			if (Call.AdvisorVerdict is { } verdict && verdict.Decision is not ToolPolicyDecision.Ask)
				return _context?.AdvisorSession?.ApplyAsync() ?? Task.CompletedTask;

			return RequestAdvisorAsync(ToolAdvisorRequest.Decide);
		}

		/// <summary>
		/// Asks the advisor to analyse the call, or to decide as well.
		/// </summary>
		/// <param name="request">Whether to advise only or to decide as well.</param>
		private Task RequestAdvisorAsync(ToolAdvisorRequest request) =>
			_context?.AdvisorSession?.RequestAsync(request) ?? Task.CompletedTask;

		/// <summary>
		/// Opens the editor on the effective arguments, or closes it when it is already open.
		/// </summary>
		private void ToggleEditor()
		{
			if (IsEditorOpen)
			{
				CloseEditor();
				return;
			}

			var effective = _context?.Arguments.Effective ?? JsonNode.Parse(Call.Arguments);
			ArgumentsText = effective is null
				? "{}"
				: effective.ToJsonString(JsonSerializationOpts.UnsafeEscapingIntended);
			EditorError = null;
			IsEditorOpen = true;
		}

		/// <summary>
		/// Parses the edited arguments, applies them to the invocation and rebuilds its presentation.
		/// </summary>
		private async Task ApplyArgumentsAsync()
		{
			JsonObject arguments;
			try
			{
				arguments = JsonNode.Parse(ArgumentsText) as JsonObject
					?? throw new JsonException();
			}
			catch (JsonException)
			{
				EditorError = LocalizationManager.LocalizeStatic("tool.consent.editor.invalid_json");
				return;
			}

			EditorError = null;
			_pendingArguments = arguments;

			// The card must show the recomputed body before the user approves, so the edit lands now and the
			// decision only repeats it.
			if (_context is { } context)
			{
				if (PersistArguments)
				{
					context.ArgumentsOverride = null;
					Call.Arguments = arguments.ToJsonString(JsonSerializationOpts.UnsafeEscaping);
				}
				else
				{
					context.ArgumentsOverride = arguments;
				}

				context.ArgumentsChanged = true;

				if (context.Services.GetService<IToolRecomputeService>() is { } recompute)
					await recompute.RunAsync(context, CancellationToken.None);
			}

			CloseEditor();
		}

		/// <summary>
		/// Closes the editor without touching the applied edit.
		/// </summary>
		private void CloseEditor()
		{
			IsEditorOpen = false;
			EditorError = null;
		}

		private void OnAdvisorPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName is not nameof(ToolAdvisorStateInfo.State))
				return;

			RaisePropertyChanged(null);
		}

		private void OnCallPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName is not nameof(ToolCall.AdvisorVerdict))
				return;

			RaisePropertyChanged(null);
		}

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (!disposing)
				return;

			Call.PropertyChanged -= OnCallPropertyChanged;
			Call.Advisor.PropertyChanged -= OnAdvisorPropertyChanged;
		}
	}
}
