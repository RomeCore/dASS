using LLMDesktopAssistant.Services;

namespace LLMDesktopAssistant.Tools.Consents
{
	/// <summary>
	/// Evaluates the approval level of a tool from the expected behaviours and the toolset policy.
	/// </summary>
	/// <remarks>
	/// Only a policy-based level reports a trigger: a fixed <c>Always*</c> level asks or denies without any
	/// behaviour, so there is nothing for a confirmation card to point at.
	/// </remarks>
	[Service(typeof(IToolApprovalService))]
	public class ToolApprovalService : IToolApprovalService
	{
		/// <inheritdoc/>
		public (ToolPolicyDecision Decision, string Message, ToolBehaviour Trigger) ApproveTool(
			ToolApprovalLevel toolApprovalLevel,
			ToolBehaviour toolExpectedBehaviour,
			ToolBehaviour autoApproveBehaviours,
			ToolBehaviour disallowedBehaviours)
		{
			switch (toolApprovalLevel)
			{
				case ToolApprovalLevel.AlwaysApprove:
					return (ToolPolicyDecision.Approve, string.Empty, ToolBehaviour.None);

				case ToolApprovalLevel.AlwaysAsk:
					return (ToolPolicyDecision.Ask, string.Empty, ToolBehaviour.None);

				case ToolApprovalLevel.AlwaysDisallow:
					return (ToolPolicyDecision.Disallow,
						"The tool execution is disallowed by the agent's settings policy.", ToolBehaviour.None);

				case ToolApprovalLevel.PolicyBased:
				case ToolApprovalLevel.PolicyApproveOrAsk:
				case ToolApprovalLevel.PolicyAutoApproveUnlessDisallowed:
				case ToolApprovalLevel.PolicyAutoDisallowUnlessApproved:
				case ToolApprovalLevel.PolicyAskOrDisallow:

					// The policy approves only when every expected behaviour is auto-approved and denies when the
					// mask forbids one, so the difference is exactly the set the card can blame.
					var askTrigger = toolExpectedBehaviour & ~autoApproveBehaviours;
					var disallowTrigger = toolExpectedBehaviour & disallowedBehaviours;

					bool autoApprove = askTrigger == ToolBehaviour.None;
					bool disallow = disallowTrigger != ToolBehaviour.None;

					switch (toolApprovalLevel)
					{
						case ToolApprovalLevel.PolicyApproveOrAsk:
							disallow = false;
							break;

						case ToolApprovalLevel.PolicyAutoApproveUnlessDisallowed:
							autoApprove = true;
							break;

						case ToolApprovalLevel.PolicyAutoDisallowUnlessApproved:
							disallow = !autoApprove;
							disallowTrigger = askTrigger;
							break;

						case ToolApprovalLevel.PolicyAskOrDisallow:
							autoApprove = false;
							break;
					}

					if (disallow)
						return (ToolPolicyDecision.Disallow, $"The tool execution is disallowed by the agent's settings policy. " +
							$"Policy disallows: {disallowedBehaviours}; the tool expected behaviour: {toolExpectedBehaviour}.",
							disallowTrigger);

					if (autoApprove)
						return (ToolPolicyDecision.Approve, string.Empty, ToolBehaviour.None);

					return (ToolPolicyDecision.Ask, string.Empty, askTrigger);

				default:
					throw new InvalidOperationException($"Invalid approval level for a tool: {toolApprovalLevel}");
			}
		}
	}
}
