using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Tools.Execution.Domain;

namespace LLMDesktopAssistant.Tools.Execution.Services
{
	/// <inheritdoc cref="IToolRecomputeService"/>
	/// <remarks>
	/// The stage computes real state, not decoration: a failure is the tool's failure and is left to the
	/// orchestrator's settlement, exactly like a failing preview.
	/// </remarks>
	[Service(typeof(IToolRecomputeService))]
	public sealed class ToolRecomputeService : IToolRecomputeService
	{
		/// <inheritdoc/>
		public async Task RunAsync(IToolExecutionContext ctx, CancellationToken ct)
		{
			// The dirty flag is the single rule: an invocation nobody has touched since the last run has
			// nothing to recompute, whichever stage is calling.
			if (!ctx.ArgumentsChanged)
				return;

			if (ctx.Descriptor.Recomputer is not { } recomputer)
			{
				ctx.ArgumentsChanged = false;
				return;
			}

			await recomputer.RecomputeAsync(ctx, ct);
			ctx.ArgumentsChanged = false;
		}
	}
}
