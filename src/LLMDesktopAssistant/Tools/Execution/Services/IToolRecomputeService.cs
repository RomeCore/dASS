using LLMDesktopAssistant.Tools.Execution.Domain;

namespace LLMDesktopAssistant.Tools.Execution.Services
{
	/// <summary>
	/// Runs the tool's argument recomputation, or does nothing when the tool declares none.
	/// </summary>
	public interface IToolRecomputeService
	{
		/// <summary>
		/// Rebuilds the argument-derived presentation of one invocation.
		/// </summary>
		/// <param name="ctx">The invocation whose arguments changed.</param>
		/// <param name="ct">Cancellation of the invocation.</param>
		Task RunAsync(IToolExecutionContext ctx, CancellationToken ct);
	}
}
