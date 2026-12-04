namespace LLMDesktopAssistant.Tools.Execution.Domain
{
	/// <summary>
	/// A tool's contribution to its own confirmation: it attaches the UI and returns the callbacks the
	/// pipeline drives while the decision and the advisor's output arrive.
	/// </summary>
	/// <remarks>
	/// The initializer runs after the final policy decision is known and before the confirmation sink
	/// asks the user, and only for the decisions listed in
	/// <see cref="IToolDescriptor.InitializedDecisions"/>. It configures the approval surface; it never
	/// waits for the user.
	/// </remarks>
	public interface IToolApprovalInitializer
	{
		/// <summary>
		/// Configures the approval surface of one invocation.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="ct">Cancellation of the invocation.</param>
		/// <returns>The callbacks and advisor inputs, or <see langword="null"/> when the tool adds nothing.</returns>
		Task<ToolApprovalContext?> InitializeApprovalAsync(IToolExecutionContext ctx, CancellationToken ct);
	}
}
