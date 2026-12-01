using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Services;

namespace LLMDesktopAssistant.Tools.Execution.Orchestrators
{
	/// <summary>
	/// The chat-restart orchestrator: the user re-runs an existing call, so policy and confirmation are
	/// skipped and the hard floor is not checked - the action is the user's own.
	/// </summary>
	/// <remarks>
	/// The body is identical to <see cref="ToolCommandOrchestrator"/> by design: the sources are different
	/// entry points and stay separate orchestrators instead of a shared helper.
	/// </remarks>
	[Service]
	public sealed class ChatRestartOrchestrator(
		IToolInitializationService initialization,
		IToolPreHookExecutionService preHook,
		IToolStreamingService streaming,
		IToolValidationService validation,
		IToolSynchronizationService synchronization,
		IToolPreviewService preview,
		IToolRecomputeService recompute,
		IToolExecutionService execution,
		IToolSettlementService settlement)
	{
		/// <summary>
		/// Runs one chat-restart invocation.
		/// </summary>
		/// <param name="ctx">The invocation context.</param>
		/// <param name="ct">Cancellation of the run.</param>
		public async Task RunAsync(IToolExecutionContext ctx, CancellationToken ct)
		{
			try
			{
				initialization.Initialize(ctx, ref ct);
				await streaming.RunAsync(ctx, StreamingMode.Once, ct);

				if (await preHook.RunAsync(ctx, ct))
				{
					validation.Validate(ctx);

					await synchronization.RunAsync(ctx, async () =>
					{
						await recompute.RunAsync(ctx, ct);
						if (!await preview.RunAsync(ctx, ct))
							return;

						await recompute.RunAsync(ctx, ct);
						await execution.RunAsync(ctx, ct);
					}, ct);
				}

				await settlement.FinalizeAsync(ctx, null, ct);
			}
			catch (Exception ex)
			{
				await settlement.FinalizeAsync(ctx, ex, ct);
			}
		}
	}
}
