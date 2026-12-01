using LLMDesktopAssistant.Tools.Execution.Domain;

namespace LLMDesktopAssistant.Tools.Execution.Services
{
	/// <summary>
	/// Creates the advisor session of a pending confirmation and starts it when the configuration says so.
	/// </summary>
	/// <remarks>
	/// The session is the panel's only way to reach the advisor: the confirmation stage owns the invocation
	/// context, so it hands out a handle instead of exposing the advisor service. An invocation the advisor
	/// cannot serve - no chat, no configuration, the advisor's own task - gets no session at all.
	/// </remarks>
	public interface IToolAdvisorExecutionService
	{
		/// <summary>
		/// Creates the advisor session for a pending confirmation, publishes it on the call and starts the
		/// automatic run when the mode is not <see cref="AdvisorMode.Manual"/>.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="approval">The tool's approval surface, or <see langword="null"/>.</param>
		/// <param name="cancellationToken">Cancels the session when the decision is made or the call ends.</param>
		/// <returns>The session, or <see langword="null"/> when the advisor does not apply to this invocation.</returns>
		IToolAdvisorSession? Begin(
			IToolExecutionContext ctx, ToolApprovalContext? approval, CancellationToken cancellationToken = default);
	}
}
