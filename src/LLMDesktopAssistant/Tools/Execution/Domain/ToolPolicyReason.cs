using System.Diagnostics.CodeAnalysis;

namespace LLMDesktopAssistant.Tools.Execution.Domain
{
	/// <summary>
	/// Where a pipeline decision came from. A tool that handles a decision itself uses this to explain
	/// the decision to the user.
	/// </summary>
	public enum ToolDecisionSource
	{
		/// <summary>
		/// The tool's own approval level.
		/// </summary>
		ApprovalLevel,

		/// <summary>
		/// The tool's policy mask overrode the agent policy.
		/// </summary>
		PolicyMask,

		/// <summary>
		/// A specifier rule produced the decision.
		/// </summary>
		Specifier,

		/// <summary>
		/// A memorized user decision produced the decision.
		/// </summary>
		Memorization,

		/// <summary>
		/// The user decided during this invocation.
		/// </summary>
		User,

		/// <summary>
		/// A confirmation hook answered in the user's place.
		/// </summary>
		Hook,

		/// <summary>
		/// The agentic advisor decided in the user's place.
		/// </summary>
		Advisor
	}

	/// <summary>
	/// A pipeline decision together with a message explaining it, carried by the call.
	/// </summary>
	/// <remarks>
	/// A plain struct with init-only members: it is persisted as a nested document and, being a value
	/// type, it cannot introduce a null-object question on the way through LiteDB.
	/// </remarks>
	public struct ToolPolicyReason
	{
		/// <summary>
		/// Initializes a reason with its source and message.
		/// </summary>
		/// <param name="source">The layer that produced the decision.</param>
		/// <param name="message">A human-readable explanation, or <see langword="null"/>.</param>
		[SetsRequiredMembers]
		public ToolPolicyReason(ToolDecisionSource source, string? message)
		{
			Source = source;
			Message = message;
		}

		/// <summary>
		/// The layer that produced the decision.
		/// </summary>
		public required ToolDecisionSource Source { get; init; }

		/// <summary>
		/// A human-readable explanation, or <see langword="null"/>.
		/// </summary>
		public string? Message { get; init; }
	}
}
