namespace LLMDesktopAssistant.Tools.Execution.Domain
{
	/// <summary>
	/// Recomputes the argument-derived state of one invocation: the tool's shared context (the content it
	/// would apply, the diff of that content, whatever else it derives) and the presentation built from it.
	/// </summary>
	/// <remarks>
	/// This is the only stage that runs more than once. It runs before preview and after every argument
	/// substitution (a hook, the advisor's verdict, the user's edit in the panel, a restart), so nothing
	/// has to cache argument-derived state between stages. The policy decision is not re-evaluated: a
	/// change the stage produces may narrow or widen what the card shows, never what was decided.
	/// </remarks>
	public interface IToolArgumentsRecomputer
	{
		/// <summary>
		/// Rebuilds the argument-derived state of one invocation.
		/// </summary>
		/// <param name="ctx">The invocation whose arguments changed.</param>
		/// <param name="ct">Cancellation of the invocation.</param>
		Task RecomputeAsync(IToolExecutionContext ctx, CancellationToken ct);
	}
}
