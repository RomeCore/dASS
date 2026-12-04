using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Tools.Execution.Domain;

namespace LLMDesktopAssistant.Tools.Execution.Sinks
{
	/// <summary>
	/// The chat world's confirmation surface. It creates the call's confirmation source, marks the call
	/// as awaiting approval and waits for the consent panel to resolve it.
	/// </summary>
	/// <remarks>
	/// The sink knows nothing about the pipeline: it only turns the call's runtime confirmation channel
	/// into a <see cref="ToolApprovalResult"/>. The "always" persistence belongs to the confirmation
	/// stage, which owns the sender agent and the settings.
	/// </remarks>
	public sealed class ChatConfirmationSink(IExecutionInfoStatusService statusService) : IConfirmationSink
	{
		/// <summary>
		/// Surfaces the confirmation and awaits the user's decision.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="approval">The callbacks and inputs the tool contributed, or <see langword="null"/>.</param>
		/// <param name="ct">Cancellation of the invocation.</param>
		/// <returns>The decision together with the memorization the user selected.</returns>
		public async Task<ToolApprovalResult> RequestAsync(
			IToolExecutionContext ctx, ToolApprovalContext? approval, CancellationToken ct)
		{
			if (ctx.Call is ToolCall chatToolCall)
			{
				using var confirmation = statusService.WithConfirmation();

				var source = new TaskCompletionSource<ToolApprovalResult>(TaskCreationOptions.RunContinuationsAsynchronously);
				chatToolCall.UserConfirmationSource = source;
				chatToolCall.DecisionValidator = approval?.ValidateDecision;

				try
				{
					return await source.Task.WaitAsync(ct);
				}
				catch (OperationCanceledException)
				{
					// The call was cancelled while it awaited the user: nobody will answer this surface, so the
					// runtime channel must not stay pending behind a card that is already closed.
					chatToolCall.UserConfirmationSource = null;
					throw;
				}
				finally
				{
					chatToolCall.DecisionValidator = null;
				}
			}
			return ToolApprovalResult.DeniedOnce("Invalid call type for chat confirmation. Expected a ToolCall.");
		}

		/// <inheritdoc/>
		public bool IsPending(IToolExecutionContext ctx) =>
			ctx.Call is ToolCall { UserConfirmationSource: { Task.IsCompleted: false } };

		/// <inheritdoc/>
		public bool TryResolve(IToolExecutionContext ctx, ToolApprovalResult result) =>
			ctx.Call is ToolCall { UserConfirmationSource: { } source } && source.TrySetResult(result);
	}
}
