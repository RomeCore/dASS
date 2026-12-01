using System.Text.Json.Nodes;

namespace LLMDesktopAssistant.Tools.Execution.Domain
{
	/// <summary>
	/// The approval payload a tool contributes to its own confirmation: the data it requests from the
	/// advisor, the extra context that goes into the advisor prompt, and the callbacks the pipeline
	/// invokes while the decision and the advisor's output arrive.
	/// </summary>
	/// <remarks>
	/// The host draws the confirmation panel; the tool never resolves the decision itself. Returning
	/// <see langword="null"/> from <see cref="IToolApprovalInitializer"/> means "no additions".
	/// The callbacks are runtime-only and are never persisted.
	/// </remarks>
	public sealed class ToolApprovalContext
	{
		/// <summary>
		/// The JSON schema of the data the advisor may return, or <see langword="null"/> when the tool
		/// requests nothing.
		/// </summary>
		public JsonObject? RequestedDataSchema { get; init; }

		/// <summary>
		/// Extra context appended to the advisor's prompt (for example a numbered list of diff hunks),
		/// or <see langword="null"/>.
		/// </summary>
		public string? AdditionalContext { get; init; }

		/// <summary>
		/// Invoked when the advisor returns data matching <see cref="RequestedDataSchema"/>, so the tool
		/// applies it to its own widget.
		/// </summary>
		public Action<IToolExecutionContext, JsonNode?>? OnDataReceived { get; init; }

		/// <summary>
		/// Invoked when the advisor substitutes the call arguments.
		/// </summary>
		public Action<IToolExecutionContext, JsonObject?>? OnArgumentsChanged { get; init; }

		/// <summary>
		/// Invoked once when the decision is approve.
		/// </summary>
		public Action<IToolExecutionContext>? OnApproved { get; init; }

		/// <summary>
		/// Invoked once when the decision is reject.
		/// </summary>
		public Action<IToolExecutionContext>? OnRejected { get; init; }

		/// <summary>
		/// Invoked once on every path that ends the invocation without an approve or reject decision:
		/// cancellation, a failing stage, a closed application.
		/// </summary>
		public Action<IToolExecutionContext>? OnCancelled { get; init; }

		/// <summary>
		/// A veto consulted when the user presses approve: a non-null string is the reason the decision
		/// cannot be made yet, and the panel shows it instead of resolving.
		/// </summary>
		public Func<string?>? ValidateDecision { get; init; }
	}
}
