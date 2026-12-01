using LLMDesktopAssistant.LLM.Domain;

namespace LLMDesktopAssistant.Tools.Consents
{
	/// <summary>
	/// Evaluates the approval level of one tool against the effective behaviours of the invocation.
	/// </summary>
	public interface IToolApprovalService
	{
		/// <summary>
		/// Decides whether the call is approved, asks the user or is denied.
		/// </summary>
		/// <param name="toolApprovalLevel">The approval level of the tool.</param>
		/// <param name="toolExpectedBehaviour">The behaviours the call will perform.</param>
		/// <param name="autoApproveBehaviours">The behaviours the toolset approves automatically.</param>
		/// <param name="disallowedBehaviours">The behaviours the toolset forbids.</param>
		/// <returns>
		/// The decision, its explanation, and the expected behaviours that caused the policy to ask or deny.
		/// The trigger is <see cref="ToolBehaviour.None"/> for a fixed <c>Always*</c> level and for an approval.
		/// </returns>
		(ToolPolicyDecision Decision, string Message, ToolBehaviour Trigger) ApproveTool(
			ToolApprovalLevel toolApprovalLevel,
			ToolBehaviour toolExpectedBehaviour,
			ToolBehaviour autoApproveBehaviours,
			ToolBehaviour disallowedBehaviours);
	}
}
