using System.Text.Json.Nodes;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Tools.Consents;
using LLMDesktopAssistant.Tools.Execution.Contexts;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Support;
using LLMDesktopAssistant.Utils;
using Serilog;

namespace LLMDesktopAssistant.Tools.Execution.Services
{
	/// <summary>
	/// The advisor's half of the confirmation race: lead delay, analysis, verdict, callbacks, settle delay
	/// and the decision it resolves when its mode allows it.
	/// </summary>
	/// <remarks>
	/// Chat-free on purpose: everything bot-specific is resolved from the invocation's services, so the same
	/// service drives the chat world and the agent-task world. An invocation without a chat has no advisor.
	/// The per-invocation work lives in <see cref="AdvisorSession"/>, which the panel can drive by hand.
	/// </remarks>
	[Service(typeof(IToolAdvisorExecutionService))]
	public sealed class ToolAdvisorExecutionService(IToolRecomputeService recompute) : IToolAdvisorExecutionService
	{
		/// <summary>
		/// The task source id of the advisor's own agent task, used to refuse recursion.
		/// </summary>
		public const string SourceId = "tool-advisor";

		/// <inheritdoc/>
		public IToolAdvisorSession? Begin(
			IToolExecutionContext ctx, ToolApprovalContext? approval, CancellationToken cancellationToken = default)
		{
			// The advisor needs a chat: its model, its working directory and its agent task live there.
			if (ctx.Chat is null)
				return null;

			// The advisor's own reads must never open another confirmation cycle.
			if (ctx is AgentTaskExecutionContext { TaskSourceId: SourceId })
				return null;

			if (ctx.Descriptor.Advisor is not { } config)
				return null;

			if (ctx.Services.GetService<IToolApprovalAdvisor>() is not { } advisor)
				return null;

			var session = new AdvisorSession(this, advisor, ctx, approval, config, cancellationToken);
			ctx.AdvisorSession = session;
			ctx.Call.Advisor.Transition(ToolAdvisorState.Available);

			// Manual means the panel will ask; every other mode starts on its own.
			if (config.Mode is not AdvisorMode.Manual)
				_ = session.StartAutomaticallyAsync();

			return session;
		}

		/// <summary>
		/// Runs one analysis and publishes its result: state, verdict, notes and the tool's callbacks.
		/// </summary>
		/// <param name="advisor">The advisor that analyses the call.</param>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="approval">The tool's approval surface, or <see langword="null"/>.</param>
		/// <param name="ct">Cancellation of the request.</param>
		/// <returns>The advice, or <see langword="null"/> when the analysis failed or the call was ended.</returns>
		private async Task<ToolApprovalAdvice?> AnalyseAsync(
			IToolApprovalAdvisor advisor, IToolExecutionContext ctx, ToolApprovalContext? approval, CancellationToken ct)
		{
			if (!ctx.Confirmation.IsPending(ctx))
				return null;

			ctx.Call.Advisor.Transition(ToolAdvisorState.Analysing);

			ToolApprovalAdvice advice;
			try
			{
				advice = await advisor.AdviseAsync(ctx, approval, ct);
			}
			catch (OperationCanceledException)
			{
				ctx.Call.Advisor.Transition(ToolAdvisorState.Available);
				throw;
			}
			catch (Exception ex)
			{
				Fail(ctx, "analysis", ex);
				return null;
			}

			ctx.Call.Advisor.Transition(ToolAdvisorState.Answered);
			ctx.Call.AdvisorVerdict = new ToolAdvisorVerdict
			{
				Decision = advice.Decision,
				UserFacingNotes = advice.UserFacingNotes
			};

			if (advice.ModelFacingNotes is { Length: > 0 } notes)
				ctx.Call.ModelFacingNotes = notes;

			// The callbacks only make sense while the decision is still pending.
			if (!ctx.Confirmation.IsPending(ctx))
				return advice;

			return await ApplyAdviceAsync(ctx, approval, advice, ct) ? advice : null;
		}

		/// <summary>
		/// Applies the substitutions the advisor made, arguments first and data second: the arguments may
		/// invalidate whatever the data refers to.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="approval">The tool's approval surface, or <see langword="null"/>.</param>
		/// <param name="advice">The advisor's advice.</param>
		/// <param name="ct">Cancellation of the request.</param>
		/// <returns><see langword="false"/> when a callback failed and the call must not continue.</returns>
		private async Task<bool> ApplyAdviceAsync(
			IToolExecutionContext ctx, ToolApprovalContext? approval, ToolApprovalAdvice advice, CancellationToken ct)
		{
			if (advice.Arguments is { } arguments)
			{
				if (advice.ArgumentsOverrideModelIntent)
				{
					ctx.ArgumentsOverride = null;
					ctx.Call.Arguments = arguments.ToJsonString(JsonSerializationOpts.UnsafeEscaping);
				}
				else
				{
					ctx.ArgumentsOverride = arguments;
				}

				ctx.ArgumentsChanged = true;

				if (!InvokeArguments(ctx, approval, arguments))
					return false;

				await recompute.RunAsync(ctx, ct);
			}

			if (advice.Data is { } data && !InvokeData(ctx, approval, data))
				return false;

			return true;
		}

		/// <summary>
		/// Applies the verdict as a decision: the settle delay, then the pending confirmation resolved with
		/// the advisor as the decision's source.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="approval">The tool's approval surface, or <see langword="null"/>.</param>
		/// <param name="advice">The advisor's advice.</param>
		/// <param name="config">The effective advisor configuration of the tool.</param>
		/// <param name="settle">Whether the verdict waits out the settle delay. Only the automatic start
		/// does: a decision the user asked for by hand has nothing to wait for.</param>
		/// <param name="ct">Cancellation of the request.</param>
		private async Task ApplyDecisionAsync(
			IToolExecutionContext ctx, ToolApprovalContext? approval, ToolApprovalAdvice advice,
			ToolAdvisorConfig config, bool settle, CancellationToken ct)
		{
			// An escalation is not a decision: the user keeps it.
			if (advice.Decision is ToolPolicyDecision.Ask)
				return;

			if (settle && config.SettleDelay is { } settleDelay && settleDelay > TimeSpan.Zero)
			{
				// The verdict is already published, so the panel can name it while the bar drains.
				ctx.Call.Advisor.Transition(ToolAdvisorState.Settling, settleDelay);

				try
				{
					await Task.Delay(settleDelay, ct);
				}
				finally
				{
					ctx.Call.Advisor.ClearCountdown();
				}
			}

			ctx.Call.Advisor.Transition(ToolAdvisorState.Answered);

			// Any interaction with the panel cancels the request, and the check below closes the last window.
			if (!ctx.Confirmation.IsPending(ctx))
				return;

			if (ctx.Call.AdvisorVerdict is not { } verdict)
				return;

			ResolveWithVerdict(ctx, approval, verdict);
		}

		/// <summary>
		/// Resolves the pending confirmation with the advisor's verdict, after the tool's veto had its say.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="approval">The tool's approval surface, or <see langword="null"/>.</param>
		/// <param name="verdict">The verdict to apply. An escalating verdict is never applied.</param>
		private static void ResolveWithVerdict(
			IToolExecutionContext ctx, ToolApprovalContext? approval, ToolAdvisorVerdict verdict)
		{
			if (verdict.Decision is ToolPolicyDecision.Ask)
				return;

			if (approval?.ValidateDecision?.Invoke() is { } veto)
			{
				Log.Information("The advisor's verdict on tool '{ToolName}' was not applied: {Reason}",
					ctx.Call.ToolName, veto);
				return;
			}

			ctx.Call.PolicyTriggerBehaviour = null;
			ctx.Call.PolicyReason = new ToolPolicyReason(ToolDecisionSource.Advisor, verdict.UserFacingNotes);
			ctx.Confirmation.TryResolve(ctx, new ToolApprovalResult
			{
				Approved = verdict.Decision is ToolPolicyDecision.Approve,
				Memorization = ToolApprovalMemorization.Once
			});
		}

		/// <summary>
		/// Invokes the tool's argument-changed callback.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="approval">The tool's approval surface, or <see langword="null"/>.</param>
		/// <param name="arguments">The substituted arguments.</param>
		/// <returns><see langword="true"/> when the callback ran or was absent.</returns>
		private static bool InvokeArguments(
			IToolExecutionContext ctx, ToolApprovalContext? approval, JsonObject arguments)
		{
			if (approval?.OnArgumentsChanged is not { } callback)
				return true;

			try
			{
				callback(ctx, arguments);
				return true;
			}
			catch (Exception ex)
			{
				FailCallback(ctx, "arguments", ex);
				return false;
			}
		}

		/// <summary>
		/// Invokes the tool's data-received callback.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="approval">The tool's approval surface, or <see langword="null"/>.</param>
		/// <param name="data">The data the advisor returned.</param>
		/// <returns><see langword="true"/> when the callback ran or was absent.</returns>
		private static bool InvokeData(
			IToolExecutionContext ctx, ToolApprovalContext? approval, JsonNode data)
		{
			if (approval?.OnDataReceived is not { } callback)
				return true;

			try
			{
				callback(ctx, data);
				return true;
			}
			catch (Exception ex)
			{
				FailCallback(ctx, "data", ex);
				return false;
			}
		}

		/// <summary>
		/// Ends the call because a tool callback failed: a tool that asked to take part in the decision must
		/// not continue with half-applied state, so the pending decision is resolved as a rejection and the
		/// confirmation stage sees the error and skips the execution.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="phase">The callback that failed.</param>
		/// <param name="exception">The failure.</param>
		private static void FailCallback(IToolExecutionContext ctx, string phase, Exception exception)
		{
			Log.Error(exception, "The advisor's {Phase} callback on tool '{ToolName}' failed.",
				phase, ctx.Call.ToolName);

			ctx.Call.Status = ToolStatus.Error;
			ctx.Call.AppendResultLine(
				$"The advisor's {phase} callback on tool '{ctx.Call.ToolName}' failed: {exception.GetBaseException().Message}");
			ctx.Call.Advisor.Transition(ToolAdvisorState.Failed);
			ctx.Call.AdvisorError = exception.GetBaseException().Message;

			ctx.Confirmation.TryResolve(ctx, ToolApprovalResult.DeniedOnce());
		}

		/// <summary>
		/// Records an advisor failure that leaves the decision to the user.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="phase">The phase that failed.</param>
		/// <param name="exception">The failure.</param>
		private static void Fail(IToolExecutionContext ctx, string phase, Exception exception)
		{
			Log.Error(exception, "The advisor failed during {Phase} for tool '{ToolName}'.",
				phase, ctx.Call.ToolName);

			ctx.Call.Advisor.Transition(ToolAdvisorState.Failed);
			ctx.Call.AdvisorError = exception.GetBaseException().Message;
		}

		/// <summary>
		/// One invocation's advisor: the panel's handle, the automatic start and the single analysis it reuses.
		/// </summary>
		/// <remarks>
		/// Requests are serialised, so a manual press during the automatic analysis waits for it instead of
		/// running two analyses at once. Every request analyses the call again, because the arguments may have
		/// changed since the previous answer.
		/// </remarks>
		private sealed class AdvisorSession(
			ToolAdvisorExecutionService owner,
			IToolApprovalAdvisor advisor,
			IToolExecutionContext ctx,
			ToolApprovalContext? approval,
			ToolAdvisorConfig config,
			CancellationToken sessionToken) : IToolAdvisorSession
		{
			private readonly SemaphoreSlim _gate = new(1, 1);

			/// <summary>
			/// The run in flight: the automatic start while it waits out its delay, or the request being analysed.
			/// Every activation replaces it, so <see cref="Cancel"/> stops the newest one.
			/// </summary>
			private CancellationTokenSource? _run;

			/// <summary>
			/// The lead-delay wait of the automatic start, or <see langword="null"/>. Cancelled on its own by
			/// <see cref="StartNow"/>, so skipping the wait is not cancelling the run.
			/// </summary>
			private CancellationTokenSource? _delay;

			/// <inheritdoc/>
			public void Cancel() => Volatile.Read(ref _run)?.Cancel();

			/// <inheritdoc/>
			public void StartNow() => Volatile.Read(ref _delay)?.Cancel();

			/// <inheritdoc/>
			public Task ApplyAsync(CancellationToken cancellationToken = default)
			{
				if (!ctx.Confirmation.IsPending(ctx) || ctx.Call.AdvisorVerdict is not { } verdict)
					return Task.CompletedTask;

				// An escalation is the user's to make; the button that calls this is disabled for it.
				if (verdict.Decision is ToolPolicyDecision.Ask)
					return Task.CompletedTask;

				// The settle wait that is still running will find the decision made and close itself.
				ctx.Call.Advisor.Transition(ToolAdvisorState.Answered);
				ResolveWithVerdict(ctx, approval, verdict);

				return Task.CompletedTask;
			}

			/// <summary>
			/// Starts the advisor on its own: waits out the lead delay, then asks for advice or for a decision
			/// depending on the mode.
			/// </summary>
			public async Task StartAutomaticallyAsync()
			{
				using var run = CancellationTokenSource.CreateLinkedTokenSource(sessionToken);
				Volatile.Write(ref _run, run);

				try
				{
					// Announced before the delay, so the panel offers to skip a run that is only scheduled.
					if (config.LeadDelay is { } leadDelay && leadDelay > TimeSpan.Zero)
					{
						ctx.Call.Advisor.Transition(ToolAdvisorState.Scheduled, leadDelay);

						using var delay = CancellationTokenSource.CreateLinkedTokenSource(run.Token);
						Volatile.Write(ref _delay, delay);

						try
						{
							await Task.Delay(leadDelay, delay.Token);
						}
						catch (OperationCanceledException) when (!run.Token.IsCancellationRequested)
						{
							// Skipped by the user: the analysis starts right away instead of the wait.
						}
						finally
						{
							if (ReferenceEquals(Volatile.Read(ref _delay), delay))
								Volatile.Write(ref _delay, null);

							ctx.Call.Advisor.ClearCountdown();
						}
					}
					else
					{
						ctx.Call.Advisor.Transition(ToolAdvisorState.Analysing);
					}

					// The session is published just before the confirmation stage starts the surface; wait for it
					// instead of analysing a decision nobody is waiting for.
					while (!ctx.Confirmation.IsPending(ctx))
						await Task.Delay(10, run.Token);

					await LaunchAsync(config.Mode is AdvisorMode.Worker
						? ToolAdvisorRequest.Decide
						: ToolAdvisorRequest.Advise, settle: true, run.Token);
				}
				catch (OperationCanceledException)
				{
					// The decision was made, the user stopped it, or the invocation ended: no verdict from here.
				}
				catch (Exception ex)
				{
					Fail(ctx, "automatic start", ex);
				}
				finally
				{
					// Only the newest run owns the state: a request that took over has already tidied after itself.
					var newest = Volatile.Read(ref _run);
					if (newest is null || ReferenceEquals(newest, run))
					{
						Volatile.Write(ref _run, null);
						ctx.Call.Advisor.ClearCountdown();

						// A run that never analysed leaves the advisor ready to be asked by hand.
						if (ctx.Call.Advisor.State is ToolAdvisorState.Scheduled)
							ctx.Call.Advisor.Transition(ToolAdvisorState.Available);
					}
				}
			}

			/// <inheritdoc/>
			public Task RequestAsync(ToolAdvisorRequest request, CancellationToken cancellationToken = default) =>
				LaunchAsync(request, settle: false, cancellationToken);

			/// <summary>
			/// Runs one request and, when it decides, applies the verdict.
			/// </summary>
			/// <param name="request">Whether to advise only or to decide as well.</param>
			/// <param name="settle">Whether a deciding request waits out the settle delay before it applies.</param>
			/// <param name="cancellationToken">Cancels the request.</param>
			/// <returns>A task that completes when the request is done.</returns>
			private async Task LaunchAsync(
				ToolAdvisorRequest request, bool settle, CancellationToken cancellationToken)
			{
				using var linked = CancellationTokenSource.CreateLinkedTokenSource(sessionToken, cancellationToken);
				Volatile.Write(ref _run, linked);

				try
				{
					await _gate.WaitAsync(linked.Token);
					try
					{
						if (!ctx.Confirmation.IsPending(ctx))
							return;

						// Every request analyses again: the arguments may have changed since the last answer.
						var advice = await owner.AnalyseAsync(advisor, ctx, approval, linked.Token);
						if (advice is null)
							return;

						if (request is ToolAdvisorRequest.Decide)
							await owner.ApplyDecisionAsync(ctx, approval, advice, config, settle, linked.Token);
					}
					finally
					{
						_gate.Release();
					}
				}
				catch (OperationCanceledException)
				{
					if (ctx.Call.Advisor.State is ToolAdvisorState.Analysing)
						ctx.Call.Advisor.Transition(ToolAdvisorState.Available);
					else if (ctx.Call.Advisor.State is ToolAdvisorState.Settling)
						ctx.Call.Advisor.Transition(ToolAdvisorState.Answered);
				}
				catch (Exception ex)
				{
					Fail(ctx, "request", ex);
				}
				finally
				{
					ctx.Call.Advisor.ClearCountdown();

					if (ReferenceEquals(Volatile.Read(ref _run), linked))
						Volatile.Write(ref _run, null);
				}
			}
		}
	}
}
