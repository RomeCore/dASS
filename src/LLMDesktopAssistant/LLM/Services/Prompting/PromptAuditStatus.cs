namespace LLMDesktopAssistant.LLM.Services.Prompting
{
	/// <summary>
	/// Where the text of a prompt audit came from, which decides what the numbers below it mean.
	/// </summary>
	public enum PromptAuditStatus
	{
		/// <summary>
		/// The sections were captured now: this is what the next request would build.
		/// </summary>
		Live,

		/// <summary>
		/// The frozen snapshot of a `Static` agent: one blob, no section states behind it.
		/// </summary>
		Static,

		/// <summary>
		/// The agent is `Static` and has no snapshot yet; it is created on the first request.
		/// </summary>
		SnapshotMissing,

		/// <summary>
		/// The effective anchor of a `Hybrid` agent: the stored text, re-rendered states.
		/// </summary>
		Anchor,

		/// <summary>
		/// The agent is `Hybrid` and has no anchor above the newest checkpoint: the next message creates one.
		/// </summary>
		AnchorPending
	}
}
