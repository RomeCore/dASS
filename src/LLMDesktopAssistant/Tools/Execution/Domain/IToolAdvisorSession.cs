namespace LLMDesktopAssistant.Tools.Execution.Domain
{
	/// <summary>
	/// The running advisor of one pending confirmation: the handle the panel uses to start it by hand.
	/// </summary>
	/// <remarks>
	/// The confirmation stage owns the invocation context and the advisor lifecycle, so a panel cannot call
	/// the advisor service directly. It gets this handle on the call instead and asks it for advice; the
	/// session already holds the context, the tool's callbacks and the cancellation of the invocation.
	/// </remarks>
	public interface IToolAdvisorSession
	{
		/// <summary>
		/// Runs the advisor now.
		/// </summary>
		/// <param name="request">Whether to advise only or to decide as well.</param>
		/// <param name="cancellationToken">Cancels the request together with the invocation.</param>
		/// <returns>
		/// A task that completes when the request is done. Requests are serialised: a press during an automatic
		/// analysis waits for it. Every request analyses the call again - the arguments may have changed.
		/// </returns>
		Task RequestAsync(ToolAdvisorRequest request, CancellationToken cancellationToken = default);

		/// <summary>
		/// Skips the rest of the lead delay and starts the analysis right away. A no-op outside
		/// <see cref="ToolAdvisorState.Scheduled"/>.
		/// </summary>
		void StartNow();

		/// <summary>
		/// Applies the verdict that is already on the call: no second analysis and no settle delay, only the
		/// tool's veto and the resolution. A no-op when there is no verdict or it escalates to the user.
		/// </summary>
		/// <param name="cancellationToken">Cancels the request together with the invocation.</param>
		/// <returns>A task that completes when the verdict is applied.</returns>
		Task ApplyAsync(CancellationToken cancellationToken = default);

		/// <summary>
		/// Stops the current activation: the automatic start still waiting out its delay, the analysis in
		/// progress, or the settle delay before a decision is applied. The session stays usable, so the panel
		/// can ask again afterwards.
		/// </summary>
		void Cancel();
	}
}
