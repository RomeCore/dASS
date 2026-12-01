using LLMDesktopAssistant.Tools;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Services;

namespace LLMDesktopAssistant.Tests.Tools.Execution
{
	/// <summary>
	/// A recording implementation of every stage service. It lets an orchestrator be exercised without a
	/// chat, a task or a real tool: the test asserts the sequence of stage calls and the exception the
	/// settlement stage received.
	/// </summary>
	internal sealed class RecordingStages : IToolInitializationService, IToolPreHookExecutionService,
		IToolStreamingService, IToolValidationService, IToolSynchronizationService, IToolPreviewService,
		IToolRecomputeService, IToolPolicyService, IToolConfirmationService, IToolExecutionService,
		IToolSettlementService
	{
		/// <summary>The stages that ran, in order.</summary>
		public List<string> Calls { get; } = [];

		/// <summary>The stage that throws <see cref="Failure"/>, or <see langword="null"/>.</summary>
		public string? FailureStage { get; init; }

		/// <summary>The exception the failing stage throws.</summary>
		public Exception? Failure { get; init; }

		/// <summary>Whether the preview stage lets the sequence continue.</summary>
		public bool PreviewContinues { get; init; } = true;

		/// <summary>Whether the confirmation stage approves the call.</summary>
		public bool Confirms { get; init; } = true;

		/// <summary>Whether the pre-use hooks let the call continue.</summary>
		public bool PreHooksContinue { get; init; } = true;

		/// <summary>Whether the settlement stage ran.</summary>
		public bool Settled { get; private set; }

		/// <summary>The exception the settlement stage received, or <see langword="null"/>.</summary>
		public Exception? SettledException { get; private set; }

		void IToolInitializationService.Initialize(IToolExecutionContext ctx, ref CancellationToken ct)
		{
			Record("initialization");
		}

		Task<bool> IToolPreHookExecutionService.RunAsync(IToolExecutionContext ctx, CancellationToken ct)
		{
			Record("pre-hook");
			return Task.FromResult(PreHooksContinue);
		}

		Task IToolStreamingService.RunAsync(IToolExecutionContext ctx, StreamingMode mode, CancellationToken ct)
		{
			Record("streaming");
			return Task.CompletedTask;
		}

		void IToolValidationService.Validate(IToolExecutionContext ctx) => Record("validation");

		async Task IToolSynchronizationService.RunAsync(IToolExecutionContext ctx, Func<Task> inner,
			CancellationToken ct)
		{
			Record("synchronization");
			await inner();
		}

		/// <summary>
		/// Silent on purpose: the real stage short-circuits on the dirty flag, so recording it would show a
		/// call count the pipeline never has.
		/// </summary>
		Task IToolRecomputeService.RunAsync(IToolExecutionContext ctx, CancellationToken ct) =>
			Task.CompletedTask;

		Task<bool> IToolPreviewService.RunAsync(IToolExecutionContext ctx, CancellationToken ct)
		{
			Record("preview");
			return Task.FromResult(PreviewContinues);
		}

		Task<ToolPolicyDecision> IToolPolicyService.EvaluateAsync(IToolExecutionContext ctx, CancellationToken ct)
		{
			Record("policy");
			return Task.FromResult(ToolPolicyDecision.Approve);
		}

		Task<bool> IToolConfirmationService.ConfirmAsync(IToolExecutionContext ctx, CancellationToken ct)
		{
			Record("confirmation");
			return Task.FromResult(Confirms);
		}

		Task IToolExecutionService.RunAsync(IToolExecutionContext ctx, CancellationToken ct)
		{
			Record("execution");
			return Task.CompletedTask;
		}

		Task IToolSettlementService.FinalizeAsync(IToolExecutionContext ctx, Exception? exception,
			CancellationToken ct)
		{
			Settled = true;
			SettledException = exception;
			Calls.Add("settlement");
			return Task.CompletedTask;
		}

		private void Record(string stage)
		{
			Calls.Add(stage);

			if (FailureStage == stage && Failure is not null)
				throw Failure;
		}
	}

	/// <summary>
	/// A result-hook stage that does nothing: settlement only needs something to call.
	/// </summary>
	internal sealed class NoResultHooks : IToolResultHookExecutionService
	{
		public Task RunAsync(IToolExecutionContext ctx, Exception? exception, CancellationToken ct = default) =>
			Task.CompletedTask;
	}
}
