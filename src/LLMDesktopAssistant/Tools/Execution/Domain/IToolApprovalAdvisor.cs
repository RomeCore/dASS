namespace LLMDesktopAssistant.Tools.Execution.Domain
{
	/// <summary>
	/// Analyses a tool call that is waiting for approval and recommends a decision.
	/// </summary>
	/// <remarks>
	/// Chat-scoped: the advisor needs the chat's model settings, its working directory and an agent task
	/// to read files. The confirmation stage resolves it from the invocation's services, so an invocation
	/// without a chat (a task launched outside one) simply has no advisor.
	/// </remarks>
	public interface IToolApprovalAdvisor
	{
		/// <summary>
		/// Analyses the pending call and returns its advice.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="approval">The tool's approval surface, or <see langword="null"/>.</param>
		/// <param name="cancellationToken">Cancels the analysis together with the invocation or the decision.</param>
		/// <returns>The advice; a failed analysis throws instead of answering.</returns>
		Task<ToolApprovalAdvice> AdviseAsync(
			IToolExecutionContext ctx, ToolApprovalContext? approval, CancellationToken cancellationToken = default);
	}
}
