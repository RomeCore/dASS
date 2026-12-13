using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.Agents.Settings;
using LLMDesktopAssistant.LLM.MVVM.PromptAudit;
using LLMDesktopAssistant.LLM.Services.Prompting;

namespace LLMDesktopAssistant.LLM.MVVM.Settings.Agents
{
	/// <summary>
	/// The shared prompt preview: a collapsible block that shows the report of <see cref="PromptAuditService"/>.
	/// </summary>
	/// <remarks>
	/// The report itself is projected by <see cref="PromptAuditReportViewModel"/>, which the message dialogs use as
	/// well - the preview only adds the collapse, the debounce and the recompute triggers. A change of the settings
	/// the hosting page edits, of the prompt mode or of the snapshot schedules a recompute; the work runs off the UI
	/// thread and a newer request cancels the older one.
	/// </remarks>
	[ViewModelFor(typeof(PromptPreviewView))]
	public sealed class PromptPreviewViewModel : ViewModelBase
	{
		private const int debounceMs = 400;

		private readonly PromptAuditService _audit;
		private readonly ChatAgentDescriptor _agent;
		private CancellationTokenSource? _pending;

		/// <summary>
		/// Initializes a new instance of the <see cref="PromptPreviewViewModel"/> class.
		/// </summary>
		/// <param name="audit">The accounting engine.</param>
		/// <param name="agent">The agent whose prompt is shown.</param>
		/// <param name="isExpanded">Whether the block starts open.</param>
		public PromptPreviewViewModel(PromptAuditService audit, ChatAgentDescriptor agent, bool isExpanded = false)
		{
			_audit = audit;
			_agent = agent;
			IsExpanded = isExpanded;

			ToggleCommand = new RelayCommand(() => IsExpanded = !IsExpanded);

			// The prompt mode and the static snapshot live on the context page, which may be the one being edited
			// while this block is open: watching the agent keeps a number from surviving the switch it describes.
			_agent.Context.PropertyChanged += AgentContext_PropertyChanged;

			Refresh();
		}

		/// <summary>
		/// Gets or sets a value indicating whether the block is open.
		/// </summary>
		public bool IsExpanded
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// Gets the command that opens and closes the block.
		/// </summary>
		public ICommand ToggleCommand { get; }

		/// <summary>
		/// Gets the report shown inside the block.
		/// </summary>
		public PromptAuditReportViewModel Report { get; } = new();

		/// <summary>
		/// Schedules a recompute. Rapid changes collapse into one, so a text field does not price the prompt per
		/// keystroke.
		/// </summary>
		public void Refresh()
		{
			_pending?.Cancel();
			_pending?.Dispose();
			_pending = new CancellationTokenSource();
			_ = RefreshCoreAsync(_pending.Token);
		}

		private async Task RefreshCoreAsync(CancellationToken cancellationToken)
		{
			try
			{
				await Task.Delay(debounceMs, cancellationToken);
				var report = await Task.Run(() => _audit.BuildAsync(_agent, cancellationToken), cancellationToken);
				await InvokeUIAsync(() => Report.Apply(report));
			}
			catch (OperationCanceledException)
			{
				// A newer request owns the block now.
			}
		}

		private void AgentContext_PropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName is nameof(AgentContextSettings.PromptMode) or nameof(AgentContextSettings.Snapshot))
				Refresh();
		}

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
			{
				_agent.Context.PropertyChanged -= AgentContext_PropertyChanged;
				_pending?.Cancel();
				_pending?.Dispose();
				_pending = null;
			}
		}
	}
}
