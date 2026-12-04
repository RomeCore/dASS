using LLMDesktopAssistant.Tools.Execution.Domain;

namespace LLMDesktopAssistant.Agents.Tasks
{
	/// <summary>
	/// A confirmation the task card has to surface: the call, the channel that resolves it and the veto
	/// the tool installed, if any.
	/// </summary>
	public class AgentToolCallConfirmationRequest : NotifyPropertyChanged
	{
		/// <summary>
		/// The call awaiting the decision.
		/// </summary>
		public required AgentToolCall ToolCall { get; init; }

		/// <summary>
		/// The channel the surface resolves with the user's decision.
		/// </summary>
		public required TaskCompletionSource<ToolApprovalResult> UserConfirmationSource { get; init; }

		/// <summary>
		/// The tool's veto on the decision, or <see langword="null"/>. A non-null string is the reason the
		/// decision cannot be made yet.
		/// </summary>
		public Func<string?>? ValidateDecision { get; init; }
	}
}
