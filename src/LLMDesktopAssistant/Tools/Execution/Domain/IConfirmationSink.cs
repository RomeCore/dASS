namespace LLMDesktopAssistant.Tools.Execution.Domain
{
	/// <summary>
	/// Shows a confirmation to the user and returns the decision. Each world provides its own
	/// implementation: the chat sink drives the consent panel through the call's confirmation source,
	/// the task sink drives the task card through its confirmation requests.
	/// </summary>
	/// <remarks>
	/// The confirmation stage stays world-agnostic by talking to this port instead of branching on
	/// <see cref="IToolExecutionContext.Source"/>. The sink always fires for an <c>Ask</c> decision,
	/// whether the tool initialized its own surface or not.
	/// </remarks>
	public interface IConfirmationSink
	{
		/// <summary>
		/// Surfaces the confirmation and awaits the user's decision.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="approval">The callbacks and inputs the tool contributed, or <see langword="null"/>.</param>
		/// <param name="ct">Cancellation of the invocation.</param>
		/// <returns>The decision together with the memorization the user selected.</returns>
		Task<ToolApprovalResult> RequestAsync(
			IToolExecutionContext ctx, ToolApprovalContext? approval, CancellationToken ct);

		/// <summary>
		/// Whether the surface is still waiting for a decision that an external co-decider may resolve.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <returns><see langword="true"/> while the pending decision can still be resolved.</returns>
		bool IsPending(IToolExecutionContext ctx);

		/// <summary>
		/// Resolves the pending confirmation from outside the surface - the advisor deciding in the user's
		/// place. The surface dismisses itself, as if the user had pressed the matching button.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="result">The decision to resolve with.</param>
		/// <returns><see langword="true"/> when a pending decision was resolved.</returns>
		bool TryResolve(IToolExecutionContext ctx, ToolApprovalResult result);
	}
}
