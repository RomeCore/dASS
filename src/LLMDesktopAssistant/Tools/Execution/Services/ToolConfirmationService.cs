using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Support;
using Serilog;

namespace LLMDesktopAssistant.Tools.Execution.Services
{
	/// <summary>
	/// The confirmation stage. It reads the final decision from the context, lets the tool initialize its
	/// own approval surface and asks the invoking world's sink; it owns no state of its own.
	/// </summary>
	/// <remarks>
	/// The tool never resolves the decision: it contributes the surface and the callbacks, the host draws
	/// the panel and the sink answers. The initializer runs for every decision listed in
	/// <see cref="IToolExecutionContext.InitializedDecisions"/>, approve and disallow included, so a tool
	/// can react to a policy denial and can attach a read-only surface when nobody will ever ask.
	/// </remarks>
	[Service(typeof(IToolConfirmationService))]
	public sealed class ToolConfirmationService(
		IToolConfirmationHookExecutionService confirmationHooks,
		IToolRecomputeService recompute,
		IToolAdvisorExecutionService advisorExecution) : IToolConfirmationService
	{
		/// <inheritdoc/>
		public async Task<bool> ConfirmAsync(IToolExecutionContext ctx, CancellationToken ct)
		{
			// The hooks answer in the user's place: they are the only point where the decision may change,
			// so every branch below reads the value they left behind. A hook refusal is a policy refusal,
			// so the tool still gets its initializer and its rejected callback.
			var hooksAccepted = await confirmationHooks.RunAsync(ctx, ct);

			var decision = ctx.PolicyDecision;

			// The hooks may have substituted the arguments. The service itself decides whether there is
			// anything to rebuild, so a call that changed nothing costs a flag check.
			await recompute.RunAsync(ctx, ct);

			ToolApprovalContext? approval = null;
			if ((decision & ctx.InitializedDecisions) != 0)
			{
				try
				{
					approval = await RequireInitializer(ctx).InitializeApprovalAsync(ctx, ct);
				}
				catch (Exception ex)
				{
					Fail(ctx, "approval initialization", ex);
					return false;
				}
			}

			if (!hooksAccepted)
			{
				// The hook already wrote the status and the reason; only the tool's callback is left.
				Invoke(ctx, approval?.OnRejected);
				return false;
			}

			if (decision == ToolPolicyDecision.Disallow)
			{
				Reject(ctx, ctx.Call.PolicyReason?.Message ?? "The tool execution was denied by the policy.");
				Invoke(ctx, approval?.OnRejected);
				return false;
			}

			if (decision != ToolPolicyDecision.Ask)
				return Invoke(ctx, approval?.OnApproved);

			ctx.Call.Status = ToolStatus.WaitingForApproval;

			using var confirmation = ctx.Services.GetService<IExecutionInfoStatusService>()?.WithConfirmation();

			var advisorCancellation = CancellationTokenSource.CreateLinkedTokenSource(ct);

			ToolApprovalResult result;
			try
			{
				// The session is published before the surface, so the panel sees it; the automatic run waits
				// for the surface to exist before it analyses.
				advisorExecution.Begin(ctx, approval, advisorCancellation.Token);
				var pending = ctx.Confirmation.RequestAsync(ctx, approval, ct);

				result = await pending;
			}
			catch (OperationCanceledException)
			{
				// Nobody will answer this surface any more, so the tool must lock whatever it showed.
				advisorCancellation.Cancel();
				ctx.AdvisorSession = null;
				ctx.Call.Advisor.Transition(ToolAdvisorState.Unavailable);
				Invoke(ctx, approval?.OnCancelled);
				throw;
			}

			// The decision is in: an unfinished analysis cannot change it any more, and the panel must not
			// start a new one.
			advisorCancellation.Cancel();
			ctx.AdvisorSession = null;
			ctx.Call.Advisor.Transition(ToolAdvisorState.Unavailable);

			// The advisor may have failed the call itself: a broken callback is an error, not a rejection.
			if (ctx.Call.Status is ToolStatus.Error)
				return false;

			return await Apply(ctx, result, approval);
		}

		/// <summary>
		/// Returns the declared initializer, or fails the call: a descriptor that declares initialized
		/// decisions without an initializer is a bug, and falling back to the generic panel would hide it.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		private static IToolApprovalInitializer RequireInitializer(IToolExecutionContext ctx) =>
			ctx.Descriptor.Approval
				?? throw new InvalidOperationException(
					$"Tool '{ctx.Call.ToolName}' declares InitializedDecisions = {ctx.InitializedDecisions} " +
					"without an approval initializer.");

		/// <summary>
		/// Applies the decision: substitutes the arguments, memorizes it, writes the notes and invokes the
		/// matching callback.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="result">The decision the sink produced.</param>
		/// <param name="approval">The tool's approval surface, or <see langword="null"/>.</param>
		private async Task<bool> Apply(
			IToolExecutionContext ctx, ToolApprovalResult result, ToolApprovalContext? approval)
		{
			// The user answered the question the policy or the hook asked: from here the decision is theirs, and the
			// card must not keep reporting a refusal by the layer that only asked. Their explanation stays; the
			// hook and the advisor recorded their own source already, so their decision is left alone.
			if (ctx.Call.PolicyReason?.Source is not (ToolDecisionSource.Advisor or ToolDecisionSource.Hook))
				ctx.Call.PolicyReason = new ToolPolicyReason(ToolDecisionSource.User, ctx.Call.PolicyReason?.Message);

			if (!result.Approved)
			{
				Reject(ctx, "User has rejected the tool execution. " +
					"Maybe it can be dangerous or unwanted to proceed.");
				Memorize(ctx, result);
				WriteNotes(ctx, result.Notes);
				Invoke(ctx, approval?.OnRejected);
				return false;
			}

			if (result.EditedArguments is { } edited)
			{
				if (result.OverrideModelIntent)
				{
					ctx.Call.Arguments = edited.ToJsonString();
					ctx.ArgumentsOverride = null;
				}
				else
				{
					ctx.ArgumentsOverride = edited;
				}

				ctx.ArgumentsChanged = true;
				await recompute.RunAsync(ctx, CancellationToken.None);
			}

			Memorize(ctx, result);
			WriteNotes(ctx, result.Notes);
			return Invoke(ctx, approval?.OnApproved);
		}

		/// <summary>
		/// Moves the call into the rejected state with an explanation the model reads as the result.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="message">The explanation.</param>
		private static void Reject(IToolExecutionContext ctx, string message)
		{
			ctx.Call.Status = ToolStatus.Rejected;
			ctx.Call.AppendResultLine(message);
		}

		/// <summary>
		/// Invokes one of the tool's approval callbacks. A throwing callback fails the call: a tool that
		/// asked to take part in the decision must not continue with half-applied state.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="callback">The callback, or <see langword="null"/>.</param>
		/// <returns><see langword="true"/> when the callback ran or was absent.</returns>
		private static bool Invoke(IToolExecutionContext ctx, Action<IToolExecutionContext>? callback)
		{
			if (callback is null)
				return true;

			try
			{
				callback(ctx);
				return true;
			}
			catch (Exception ex)
			{
				Fail(ctx, "approval callback", ex);
				return false;
			}
		}

		/// <summary>
		/// Fails the call with a model-readable explanation of what the approval step could not do.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="phase">The phase that failed.</param>
		/// <param name="exception">The failure.</param>
		private static void Fail(IToolExecutionContext ctx, string phase, Exception exception)
		{
			Log.Error(exception, "Tool '{ToolName}' failed during {Phase}.", ctx.Call.ToolName, phase);

			ctx.Call.Status = ToolStatus.Error;
			ctx.Call.AppendResultLine(
				$"The {phase} of tool '{ctx.Call.ToolName}' failed: {exception.GetBaseException().Message}");
		}

		/// <summary>
		/// Writes the note the model reads together with the result. Both the panel and the advisor write
		/// the same field, so the latest writer wins.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="notes">The note, or <see langword="null"/>.</param>
		private static void WriteNotes(IToolExecutionContext ctx, string? notes)
		{
			if (!string.IsNullOrWhiteSpace(notes))
				ctx.Call.ModelFacingNotes = notes.Trim();
		}

		private static void Memorize(IToolExecutionContext ctx, ToolApprovalResult approval) =>
			ctx.Consent?.Memorize(approval);
	}
}
