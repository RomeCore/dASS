using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.Agents.Tasks;
using LLMDesktopAssistant.Controls.Icons;
using LLMDesktopAssistant.Tools.Execution.Contexts;
using LLMDesktopAssistant.Tools.Execution.Domain;

namespace LLMDesktopAssistant.Addons.Use
{
	/// <summary>
	/// A provider that exposes one addon kind to the <c>addon-use</c> tool: it supplies the candidates
	/// available in the current context and performs the use (loads the addon content).
	/// </summary>
	public interface IAddonUseProvider
	{
		/// <summary>
		/// Gets the addon kind served by the provider.
		/// </summary>
		AddonKind Kind { get; }

		/// <summary>
		/// Gets the candidates available in the specified context.
		/// </summary>
		IEnumerable<AddonUseCandidate> GetCandidates(AddonUseContext context);

		/// <summary>
		/// Uses the specified candidate.
		/// </summary>
		Task<AddonUseOutcome> UseAsync(AddonUseContext context, AddonUseCandidate candidate,
			CancellationToken cancellationToken = default);
	}

	/// <summary>
	/// A registered provider with the qualified name prefix taken from its addon type descriptor.
	/// </summary>
	public sealed record AddonUseProviderRegistration(IAddonUseProvider Provider, string Qualifier);

	/// <summary>
	/// One addon candidate supplied by a use provider.
	/// </summary>
	public sealed class AddonUseCandidate
	{
		public required IAddonUseProvider Provider { get; init; }

		public required string Name { get; init; }

		public ImmutableList<string> Aliases { get; init; } = [];

		public required object Value { get; init; }
	}

	/// <summary>
	/// The context of one <c>addon-use</c> call: the tool invocation context plus the caller world data.
	/// </summary>
	public sealed class AddonUseContext
	{
		public required IToolExecutionContext ToolContext { get; init; }

		public ChatAgentDescriptor? Agent { get; init; }

		public bool IsTask { get; init; }

		public ImmutableList<AgentSkill> TaskSkills { get; init; } = [];

		public ImmutableList<TaskMemoryBlock> TaskMemoryBlocks { get; init; } = [];
	}

	/// <summary>
	/// The result of using an addon.
	/// </summary>
	public sealed class AddonUseOutcome
	{
		public required bool Success { get; init; }

		public string? Content { get; init; }

		public VisualIconKind? Icon { get; init; }

		public string? StatusTitle { get; init; }

		public bool? UseMarkdown { get; init; }
	}

	/// <summary>
	/// The resolved target of an <c>addon-use</c> call.
	/// </summary>
	public sealed class AddonUseTarget
	{
		public required AddonUseCandidate Candidate { get; init; }
	}
}
