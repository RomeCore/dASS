using System.Text.Json.Nodes;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Tools;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Utils.Attachments;

namespace LLMDesktopAssistant.LLM.Domain
{
	/// <summary>
	/// Represents a tool call within a chat message.
	/// </summary>
	public class ToolCall : ChatObjectBase, IToolCall
	{
		/// <summary>
		/// Gets or sets the name of the tool being called.
		/// </summary>
		public required string ToolName { get; init; }

		/// <summary>
		/// Gets or sets the title of the tool call, which can be localized.
		/// </summary>
		public LocaleKeyBase? Title
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// Gets or sets the LLM API-specific tool call ID that is used by the LLM
		/// to correctly bind each tool call to the tool result message.
		/// </summary>
		public required string ToolCallId { get; init; }

		/// <summary>
		/// Gets or sets the arguments passed to the tool. These are typically in JSON format.
		/// </summary>
		public string Arguments
		{
			get;
			set => SetProperty(ref field, value);
		} = "{}";

		/// <summary>
		/// Gets or sets the status of the tool call.
		/// </summary>
		public ToolStatus Status
		{
			get;
			set
			{
				if (SetProperty(ref field, value))
					RaisePropertyChanged(nameof(IsCompleted));
			}
		}

		/// <summary>
		/// The status icon to be displayed. This will be shown next to the main title (that contains tool name).
		/// </summary>
		public VisualIconKind? StatusIcon
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The title of the status that will be shown next to the main title (that contains tool name).
		/// </summary>
		public string? StatusTitle
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The final pipeline decision with its explanation, or <see langword="null"/> until the decision
		/// is made. Persisted with the call, so a reloaded card still explains itself.
		/// </summary>
		public ToolPolicyReason? PolicyReason
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The advisor's verdict on the pending confirmation, or <see langword="null"/> when the advisor
		/// did not run. Persisted even when the user decided first.
		/// </summary>
		public ToolAdvisorVerdict? AdvisorVerdict
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The behaviours that made the toolset policy ask or deny the call, or <see langword="null"/> when
		/// the decision was not policy-caused. Persisted with the call.
		/// </summary>
		public ToolBehaviour? PolicyTriggerBehaviour
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The advisor's live stage with its countdown window. Not persisted.
		/// </summary>
		public ToolAdvisorStateInfo Advisor { get; } = new();

		/// <summary>
		/// The invocation context of the pending confirmation, or <see langword="null"/>. Runtime-only.
		/// </summary>
		public IToolExecutionContext? ExecutionContext
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The reason the advisor failed, to be shown to the user, or <see langword="null"/>. Runtime-only.
		/// </summary>
		public string? AdvisorError
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The note the model reads together with the result, or <see langword="null"/>. Written by the
		/// confirmation panel and by the advisor, and projected by the prompt system.
		/// </summary>
		public string? ModelFacingNotes
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// Gets or sets the content of the result returned by the tool.
		/// </summary>
		public string? ResultContent
		{
			get;
			set => SetProperty(ref field, value);
		} = string.Empty;

		/// <summary>
		/// Gets or sets a value indicating whether the tool call result can be compacted.
		/// </summary>
		public bool CanBeCompacted
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// Gets or sets a value indicating whether the result content should be displayed using Markdown formatting.
		/// </summary>
		public bool UseMarkdown
		{
			get;
			set => SetProperty(ref field, value);
		} = false;

		/// <summary>
		/// Gets or sets the optional structured result. Usable for external APIs that calls tools, like MCP, Lua API, dASS RPC API (that used by external processes like Python).
		/// </summary>
		public JsonNode? StructuredResult
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The veto the tool's approval initializer installed for this invocation, or <see langword="null"/>.
		/// Runtime-only: the consent panel consults it before resolving an approval.
		/// </summary>
		public Func<string?>? DecisionValidator
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// Gets or sets the pending confirmation the UI resolves: the approval decision with the
		/// memorization the user selected, the optional notes and the optional argument edit.
		/// Runtime-only; the confirmation service creates it, the consent surface completes it.
		/// </summary>
		public TaskCompletionSource<ToolApprovalResult>? UserConfirmationSource
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// Gets or sets the expected behaviour of the tool call.
		/// </summary>
		public ToolBehaviour? ExpectedBehaviour
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The per-invocation cancellation source. Runtime-only: it is never persisted and is replaced
		/// before a restart.
		/// </summary>
		public CancellationTokenSource? CancellationTokenSource
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The pending wait for synchronization keys, or <see langword="null"/> when the invocation is
		/// not queued. Runtime-only: the synchronizer installs it while the call is queued and cancelling
		/// it releases the call from the wait, so it runs without claiming any key.
		/// </summary>
		public CancellationTokenSource? SynchronizationWait
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The progress of the tool execution. <see langword="null"/> means indeterminate.
		/// </summary>
		public double? Progress
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The minimum of the progress range.
		/// </summary>
		public double MinProgress
		{
			get;
			set => SetProperty(ref field, value);
		} = 0.0;

		/// <summary>
		/// The maximum of the progress range.
		/// </summary>
		public double MaxProgress
		{
			get;
			set => SetProperty(ref field, value);
		} = 1.0;

		/// <summary>
		/// Reports progress together with the range it belongs to.
		/// </summary>
		/// <param name="value">The current value, or <see langword="null"/> for indeterminate progress.</param>
		/// <param name="min">The minimum of the range.</param>
		/// <param name="max">The maximum of the range.</param>
		public void SetProgress(double? value, double min, double max)
		{
			MinProgress = min;
			MaxProgress = max;
			Progress = value;
		}

		/// <summary>
		/// Gets a value indicating whether the tool call has been completed (e.g. not processing or pending).
		/// This means this tool call has finished or been loaded from database. Completion is the terminal
		/// <see cref="Status"/>; there is no separate completion handle.
		/// </summary>
		public bool IsCompleted => Status.IsTerminal();

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				try
				{
					CancellationTokenSource?.Cancel();
				}
				catch { }
				CancellationTokenSource?.Dispose();

				try
				{
					SynchronizationWait?.Cancel();
				}
				catch { }
				SynchronizationWait?.Dispose();
			}

			base.Dispose(disposing);
		}
	}
}