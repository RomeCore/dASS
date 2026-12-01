namespace LLMDesktopAssistant.Tools.Execution.Domain
{
	/// <summary>
	/// The advisor's verdict on a pending confirmation: what it recommends and what it wants the user
	/// to read.
	/// </summary>
	/// <remarks>
	/// A plain struct with settable members on purpose: LiteDB has to serialize it as a nested document
	/// and record structs do not round-trip.
	/// </remarks>
	public struct ToolAdvisorVerdict
	{
		/// <summary>
		/// The decision the advisor recommends. <see cref="ToolPolicyDecision.Ask"/> means "I cannot
		/// decide, escalate to the user".
		/// </summary>
		public required ToolPolicyDecision Decision { get; init; }

		/// <summary>
		/// The explanation shown in the confirmation panel, or <see langword="null"/>.
		/// </summary>
		public required string? UserFacingNotes { get; init; }
	}
}
