using System.Text.Json.Nodes;

namespace LLMDesktopAssistant.Tools.Execution.Domain
{
	/// <summary>
	/// What the advisor produced for one pending confirmation: the decision it recommends, the text for the
	/// user and the model, and the substitutions it made.
	/// </summary>
	/// <remarks>
	/// Runtime-only. The part that outlives the confirmation is <see cref="ToolAdvisorVerdict"/> on the
	/// call, which keeps the decision and the user-facing text.
	/// </remarks>
	public sealed class ToolApprovalAdvice
	{
		/// <summary>
		/// The decision the advisor recommends. <see cref="ToolPolicyDecision.Ask"/> means "escalate to the
		/// user".
		/// </summary>
		public required ToolPolicyDecision Decision { get; init; }

		/// <summary>
		/// The explanation shown in the confirmation panel, or <see langword="null"/>.
		/// </summary>
		public string? UserFacingNotes { get; init; }

		/// <summary>
		/// The text the model reads together with the result, or <see langword="null"/>.
		/// </summary>
		public string? ModelFacingNotes { get; init; }

		/// <summary>
		/// The corrected arguments, or <see langword="null"/> when the advisor left them alone.
		/// </summary>
		public JsonObject? Arguments { get; init; }

		/// <summary>
		/// Whether <see cref="Arguments"/> replaces the persisted model intent instead of going to the
		/// ephemeral hook channel.
		/// </summary>
		public bool ArgumentsOverrideModelIntent { get; init; }

		/// <summary>
		/// The data the advisor returned for the tool's requested schema, or <see langword="null"/>.
		/// </summary>
		public JsonNode? Data { get; init; }
	}
}
