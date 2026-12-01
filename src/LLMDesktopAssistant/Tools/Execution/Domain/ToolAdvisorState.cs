namespace LLMDesktopAssistant.Tools.Execution.Domain
{
	/// <summary>
	/// The lifecycle of the agentic advisor for one pending confirmation.
	/// </summary>
	/// <remarks>
	/// Runtime-only: only the verdict is persisted. A reloaded call that never got an answer reads as
	/// <see cref="Unavailable"/>, which is exactly what happened. The two countdown stages are states of
	/// their own, because "is it waiting for its lead delay" and "is it analysing" ask for different words
	/// and only the first has a known end.
	/// </remarks>
	public enum ToolAdvisorState
	{
		/// <summary>
		/// The advisor does not apply to this invocation: no chat, no configuration, or the advisor's own task.
		/// </summary>
		Unavailable,

		/// <summary>
		/// The confirmation holds an advisor session and nothing is running: the user may ask it.
		/// </summary>
		Available,

		/// <summary>
		/// The automatic start is waiting out its lead delay before it analyses.
		/// </summary>
		Scheduled,

		/// <summary>
		/// The advisor is analysing the call right now; the end is not known in advance.
		/// </summary>
		Analysing,

		/// <summary>
		/// The verdict is published and is waiting out its settle delay before it is applied.
		/// </summary>
		Settling,

		/// <summary>
		/// The advisor answered and nothing is running; the verdict is on the call.
		/// </summary>
		Answered,

		/// <summary>
		/// The advisor failed or timed out; the reason is in <c>AdvisorError</c>.
		/// </summary>
		Failed
	}
}
