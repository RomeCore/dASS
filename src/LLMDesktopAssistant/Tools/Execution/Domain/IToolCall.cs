using System.Text.Json.Nodes;
using LLMDesktopAssistant.Controls.Icons;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.Tools.Consents;
using LLMDesktopAssistant.Utils.Attachments;

namespace LLMDesktopAssistant.Tools.Execution.Domain
{
	/// <summary>
	/// The state of a single tool invocation. Fat but neutral: both worlds project their concrete call
	/// onto it, and the chat-only members stay on the concrete implementation.
	/// </summary>
	/// <remarks>
	/// This is the object the tool writes its output into. There is no completion handle and no result
	/// payload: the main executor's task is the completion, and everything it produces lands here.
	/// The confirmation TCS and the cancellation source are runtime-only and are never persisted.
	/// </remarks>
	public interface IToolCall : IChatAttachmentHost
	{
		/// <summary>
		/// The name of the tool that is being called, as the model emitted it (after alias resolution).
		/// </summary>
		string ToolName { get; }

		/// <summary>
		/// The LLM API-specific id the call is bound by, or an empty string when the call has none.
		/// </summary>
		string ToolCallId { get; }

		/// <summary>
		/// The model's intent as raw JSON. Editing this at approval substitutes the intent and is
		/// persisted; the effective arguments are read through <see cref="IToolExecutionContext.Arguments"/>.
		/// </summary>
		string Arguments { get; set; }

		/// <summary>
		/// The lifecycle status of the call. The pipeline moves it through streaming, preview,
		/// confirmation, execution and settlement; the UI binds to it.
		/// </summary>
		ToolStatus Status { get; set; }

		/// <summary>
		/// The expected behaviour of the call, determined by preview or by the descriptor default. It is
		/// the input of the policy stage.
		/// </summary>
		ToolBehaviour? ExpectedBehaviour { get; set; }

		/// <summary>
		/// The content the tool produced. The chat prompt is built from this value on the next request,
		/// so a restart that rewrites it is visible to the model without a new turn.
		/// </summary>
		string? ResultContent { get; set; }

		/// <summary>
		/// Whether <see cref="ResultContent"/> is Markdown and should be rendered accordingly.
		/// </summary>
		bool UseMarkdown { get; set; }

		/// <summary>
		/// An optional structured result for APIs that consume tools outside the chat UI (MCP, the Lua
		/// API, the external process bridge), or <see langword="null"/>.
		/// </summary>
		JsonNode? StructuredResult { get; set; }

		/// <summary>
		/// The icon shown next to the call title while it runs. Streaming analytics and main execution
		/// may update it.
		/// </summary>
		VisualIconKind? StatusIcon { get; set; }

		/// <summary>
		/// The status title shown next to the call title while it runs, or <see langword="null"/>.
		/// </summary>
		string? StatusTitle { get; set; }

		/// <summary>
		/// The final pipeline decision with its explanation, or <see langword="null"/> until the decision
		/// is made. Persisted with the call, so a reloaded card still explains itself.
		/// </summary>
		ToolPolicyReason? PolicyReason { get; set; }

		/// <summary>
		/// The advisor's verdict on the pending confirmation, or <see langword="null"/> when the advisor
		/// did not run. Persisted even when the user decided first.
		/// </summary>
		ToolAdvisorVerdict? AdvisorVerdict { get; set; }

		/// <summary>
		/// The behaviours that made the toolset policy ask or deny the call, or <see langword="null"/> when
		/// the decision was not policy-caused. Persisted with the call, so a reloaded card still shows why it
		/// asked.
		/// </summary>
		ToolBehaviour? PolicyTriggerBehaviour { get; set; }

		/// <summary>
		/// The advisor's live stage with its countdown window. Not persisted: an interrupted advisor reads as
		/// "did not run".
		/// </summary>
		ToolAdvisorStateInfo Advisor { get; }

		/// <summary>
		/// The invocation context of the pending confirmation, or <see langword="null"/>. Runtime-only: the
		/// panel reads the effective arguments and resolves the decision through it.
		/// </summary>
		/// <remarks>
		/// Set by the confirmation stage right before the surface appears and cleared when the decision is made,
		/// so the reference never outlives the confirmation and never reaches the database.
		/// </remarks>
		IToolExecutionContext? ExecutionContext { get; set; }

		/// <summary>
		/// The reason the advisor failed, to be shown to the user, or <see langword="null"/>. Runtime-only.
		/// </summary>
		string? AdvisorError { get; set; }

		/// <summary>
		/// The note the model reads together with the result, or <see langword="null"/>. Written by the
		/// confirmation panel and by the advisor, and projected by the prompt system.
		/// </summary>
		string? ModelFacingNotes { get; set; }

		/// <summary>
		/// The per-invocation cancellation source. Runtime-only; it is linked with the run token when the
		/// invocation starts and replaced before a restart, so the UI can cancel one call without
		/// touching its siblings.
		/// </summary>
		CancellationTokenSource? CancellationTokenSource { get; set; }

		/// <summary>
		/// The pending wait for synchronization keys, or <see langword="null"/> when the invocation is
		/// not queued. Runtime-only, like <see cref="CancellationTokenSource"/>.
		/// </summary>
		/// <remarks>
		/// Cancelling it does not abort the invocation: it releases the invocation from the wait, so it
		/// runs without claiming any key. The cancelled source stays installed, which is how a card tells a
		/// skipped run from an ordinary one.
		/// </remarks>
		CancellationTokenSource? SynchronizationWait { get; set; }

		/// <summary>
		/// The current progress value, or <see langword="null"/> for indeterminate progress.
		/// </summary>
		double? Progress { get; set; }

		/// <summary>
		/// The minimum of the progress range.
		/// </summary>
		double MinProgress { get; set; }

		/// <summary>
		/// The maximum of the progress range.
		/// </summary>
		double MaxProgress { get; set; }

		/// <summary>
		/// Reports progress together with the range it belongs to.
		/// </summary>
		/// <param name="value">The current value, or <see langword="null"/> for indeterminate progress.</param>
		/// <param name="min">The minimum of the range.</param>
		/// <param name="max">The maximum of the range.</param>
		void SetProgress(double? value, double min, double max);
	}
}
