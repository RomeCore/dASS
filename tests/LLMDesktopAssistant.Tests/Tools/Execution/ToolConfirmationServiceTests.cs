using System.Text.Json.Nodes;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.Tests.Tools;
using LLMDesktopAssistant.Tools;
using LLMDesktopAssistant.Tools.Consents;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Services;
using LLMDesktopAssistant.Tools.Execution.Support;
using Xunit;

namespace LLMDesktopAssistant.Tests.Tools.Execution
{
	public class ToolConfirmationServiceTests
	{
		[Fact]
		public async Task Ask_WithoutInitializer_AsksTheSink()
		{
			var sink = new FixedConfirmationSink(ToolApprovalResult.ApprovedOnce());
			var tool = ToolTestContext.CreateTool("plain");
			var session = ToolTestContext.Create(tool, confirmation: sink);
			session.Context.PolicyDecision = ToolPolicyDecision.Ask;

			Assert.True(await Confirm(session));
			Assert.Equal(1, sink.Calls);
		}

		[Fact]
		public async Task Ask_RejectedByTheSink_RejectsTheCall()
		{
			var sink = new FixedConfirmationSink(ToolApprovalResult.DeniedOnce());
			var tool = ToolTestContext.CreateTool("plain");
			var session = ToolTestContext.Create(tool, confirmation: sink);
			session.Context.PolicyDecision = ToolPolicyDecision.Ask;

			Assert.False(await Confirm(session));
			Assert.Equal(ToolStatus.Rejected, session.Call.Status);
		}

		[Fact]
		public async Task Ask_WithInitializer_RunsTheInitializerAndOnApproved()
		{
			var initialized = 0;
			var approved = 0;
			var sink = new FixedConfirmationSink(ToolApprovalResult.ApprovedOnce());
			var tool = ToolTestContext.CreateTool("with-initializer",
				info => info.InitializedDecisions = ToolPolicyDecision.Ask,
				approval: (Func<IToolExecutionContext, CancellationToken, Task<ToolApprovalContext?>>)((_, _) =>
				{
					initialized++;
					return Task.FromResult<ToolApprovalContext?>(new ToolApprovalContext
					{
						OnApproved = _ => approved++
					});
				}));
			var session = ToolTestContext.Create(tool, confirmation: sink);
			session.Context.PolicyDecision = ToolPolicyDecision.Ask;

			Assert.True(await Confirm(session));
			Assert.Equal(1, initialized);
			Assert.Equal(1, approved);
		}

		[Fact]
		public async Task Ask_RejectedByTheSink_RunsOnRejected()
		{
			var rejected = 0;
			var sink = new FixedConfirmationSink(ToolApprovalResult.DeniedOnce());
			var tool = ToolTestContext.CreateTool("with-initializer",
				info => info.InitializedDecisions = ToolPolicyDecision.Ask,
				approval: (Func<IToolExecutionContext, CancellationToken, Task<ToolApprovalContext?>>)((_, _) =>
					Task.FromResult<ToolApprovalContext?>(new ToolApprovalContext
					{
						OnRejected = _ => rejected++
					})));
			var session = ToolTestContext.Create(tool, confirmation: sink);
			session.Context.PolicyDecision = ToolPolicyDecision.Ask;

			Assert.False(await Confirm(session));
			Assert.Equal(1, rejected);
			Assert.Equal(ToolStatus.Rejected, session.Call.Status);
		}

		[Fact]
		public async Task Approve_InitializesAndNeverAsksTheSink()
		{
			var approved = 0;
			var sink = new FixedConfirmationSink(ToolApprovalResult.DeniedOnce());
			var tool = ToolTestContext.CreateTool("auto-approved",
				info => info.InitializedDecisions = ToolPolicyDecision.Approve,
				approval: (Func<IToolExecutionContext, CancellationToken, Task<ToolApprovalContext?>>)((_, _) =>
					Task.FromResult<ToolApprovalContext?>(new ToolApprovalContext
					{
						OnApproved = _ => approved++
					})));
			var session = ToolTestContext.Create(tool, confirmation: sink);
			session.Context.PolicyDecision = ToolPolicyDecision.Approve;

			Assert.True(await Confirm(session));
			Assert.Equal(0, sink.Calls);
			Assert.Equal(1, approved);
		}

		[Fact]
		public async Task Disallow_InitializesRejectsAndNeverAsksTheSink()
		{
			var rejected = 0;
			var sink = new FixedConfirmationSink(ToolApprovalResult.ApprovedOnce());
			var tool = ToolTestContext.CreateTool("policy-denied",
				info => info.InitializedDecisions = ToolPolicyDecision.Disallow,
				approval: (Func<IToolExecutionContext, CancellationToken, Task<ToolApprovalContext?>>)((_, _) =>
					Task.FromResult<ToolApprovalContext?>(new ToolApprovalContext
					{
						OnRejected = _ => rejected++
					})));
			var session = ToolTestContext.Create(tool, confirmation: sink);
			session.Context.PolicyDecision = ToolPolicyDecision.Disallow;
			session.Call.PolicyReason = new ToolPolicyReason(ToolDecisionSource.ApprovalLevel, "policy says no");

			Assert.False(await Confirm(session));
			Assert.Equal(0, sink.Calls);
			Assert.Equal(1, rejected);
			Assert.Equal(ToolStatus.Rejected, session.Call.Status);
			Assert.Contains("policy says no", session.Call.ResultContent ?? string.Empty);
		}

		[Fact]
		public async Task Disallow_WithoutAReason_UsesTheDefaultMessage()
		{
			var tool = ToolTestContext.CreateTool("policy-denied");
			var session = ToolTestContext.Create(tool);
			session.Context.PolicyDecision = ToolPolicyDecision.Disallow;

			Assert.False(await Confirm(session));
			Assert.Contains("denied by the policy", session.Call.ResultContent ?? string.Empty);
		}

		[Fact]
		public async Task DeclaredInitializerWithoutDelegate_FailsTheCall()
		{
			// Built directly: the factory rejects a declared decision without an initializer.
			var tool = new ToolInfo
			{
				Name = "broken",
				Description = "Declares an initialized decision without an initializer.",
				InitializedDecisions = ToolPolicyDecision.Ask
			};
			var session = ToolTestContext.Create(tool);
			session.Context.PolicyDecision = ToolPolicyDecision.Ask;

			Assert.False(await Confirm(session));
			Assert.Equal(ToolStatus.Error, session.Call.Status);
		}

		[Fact]
		public async Task InitializerThrowing_FailsTheCall()
		{
			var tool = ToolTestContext.CreateTool("throwing",
				info => info.InitializedDecisions = ToolPolicyDecision.Ask,
				approval: (Func<IToolExecutionContext, CancellationToken, Task<ToolApprovalContext?>>)((_, _) =>
					throw new InvalidOperationException("boom")));
			var session = ToolTestContext.Create(tool);
			session.Context.PolicyDecision = ToolPolicyDecision.Ask;

			Assert.False(await Confirm(session));
			Assert.Equal(ToolStatus.Error, session.Call.Status);
			Assert.Contains("boom", session.Call.ResultContent ?? string.Empty);
		}

		[Fact]
		public async Task CallbackThrowing_FailsTheCall()
		{
			var sink = new FixedConfirmationSink(ToolApprovalResult.ApprovedOnce());
			var tool = ToolTestContext.CreateTool("throwing-callback",
				info => info.InitializedDecisions = ToolPolicyDecision.Ask,
				approval: (Func<IToolExecutionContext, CancellationToken, Task<ToolApprovalContext?>>)((_, _) =>
					Task.FromResult<ToolApprovalContext?>(new ToolApprovalContext
					{
						OnApproved = _ => throw new InvalidOperationException("callback boom")
					})));
			var session = ToolTestContext.Create(tool, confirmation: sink);
			session.Context.PolicyDecision = ToolPolicyDecision.Ask;

			Assert.False(await Confirm(session));
			Assert.Equal(ToolStatus.Error, session.Call.Status);
		}

		[Fact]
		public async Task CancelledSink_RunsOnCancelledAndRethrows()
		{
			var cancelled = 0;
			var tool = ToolTestContext.CreateTool("cancellable",
				info => info.InitializedDecisions = ToolPolicyDecision.Ask,
				approval: (Func<IToolExecutionContext, CancellationToken, Task<ToolApprovalContext?>>)((_, _) =>
					Task.FromResult<ToolApprovalContext?>(new ToolApprovalContext
					{
						OnCancelled = _ => cancelled++
					})));
			var session = ToolTestContext.Create(tool, confirmation: new CancellingSink());
			session.Context.PolicyDecision = ToolPolicyDecision.Ask;

			await Assert.ThrowsAsync<OperationCanceledException>(() => Confirm(session));
			Assert.Equal(1, cancelled);
		}

		[Fact]
		public async Task EditedArguments_OverrideTheModelIntent()
		{
			var edited = JsonNode.Parse("""{"path":"new.txt"}""");
			var sink = new FixedConfirmationSink(new ToolApprovalResult
			{
				Approved = true,
				Memorization = ToolApprovalMemorization.Once,
				EditedArguments = edited,
				OverrideModelIntent = true
			});
			var tool = ToolTestContext.CreateTool("editing");
			var session = ToolTestContext.Create(tool, JsonNode.Parse("""{"path":"old.txt"}"""),
				confirmation: sink);
			session.Context.PolicyDecision = ToolPolicyDecision.Ask;

			Assert.True(await Confirm(session));
			Assert.Equal("new.txt", JsonNode.Parse(session.Call.Arguments)?["path"]?.GetValue<string>());
			Assert.Null(session.Context.ArgumentsOverride);
		}

		[Fact]
		public async Task EditedArguments_StayEphemeral_WhenTheIntentIsKept()
		{
			var edited = JsonNode.Parse("""{"path":"new.txt"}""");
			var sink = new FixedConfirmationSink(new ToolApprovalResult
			{
				Approved = true,
				Memorization = ToolApprovalMemorization.Once,
				EditedArguments = edited,
				OverrideModelIntent = false
			});
			var tool = ToolTestContext.CreateTool("editing-ephemeral");
			var session = ToolTestContext.Create(tool, JsonNode.Parse("""{"path":"old.txt"}"""),
				confirmation: sink);
			session.Context.PolicyDecision = ToolPolicyDecision.Ask;

			Assert.True(await Confirm(session));
			Assert.Equal("new.txt", session.Context.Arguments.Effective?["path"]?.GetValue<string>());
			Assert.Equal("old.txt", JsonNode.Parse(session.Call.Arguments)?["path"]?.GetValue<string>());
			Assert.Same(edited, session.Context.ArgumentsOverride);
		}

		[Fact]
		public async Task SinkNotes_LandOnTheCall()
		{
			var sink = new FixedConfirmationSink(new ToolApprovalResult
			{
				Approved = true,
				Memorization = ToolApprovalMemorization.Once,
				Notes = "  be careful  "
			});
			var tool = ToolTestContext.CreateTool("noting");
			var session = ToolTestContext.Create(tool, confirmation: sink);
			session.Context.PolicyDecision = ToolPolicyDecision.Ask;

			Assert.True(await Confirm(session));
			Assert.Equal("be careful", session.Call.ModelFacingNotes);
		}

		[Fact]
		public async Task SinkDecision_IsMemorized()
		{
			var memorization = new RecordingMemorization();
			var sink = new FixedConfirmationSink(new ToolApprovalResult
			{
				Approved = true,
				Memorization = ToolApprovalMemorization.Session,
				Notes = "remember it"
			});
			var tool = ToolTestContext.CreateTool("memorizing");
			var session = ToolTestContext.Create(tool, confirmation: sink, memorization: memorization);
			session.Context.PolicyDecision = ToolPolicyDecision.Ask;

			Assert.True(await Confirm(session));

			var consent = Assert.Single(memorization.Consents);
			Assert.True(consent.Approved);
			Assert.Equal(ToolApprovalMemorization.Session, consent.Memorization);
		}

		[Fact]
		public async Task ValidateDecision_ReachesTheSink()
		{
			var captured = new CapturingSink();
			var tool = ToolTestContext.CreateTool("validated",
				info => info.InitializedDecisions = ToolPolicyDecision.Ask,
				approval: (Func<IToolExecutionContext, CancellationToken, Task<ToolApprovalContext?>>)((_, _) =>
					Task.FromResult<ToolApprovalContext?>(new ToolApprovalContext
					{
						ValidateDecision = () => "not yet"
					})));
			var session = ToolTestContext.Create(tool, confirmation: captured);
			session.Context.PolicyDecision = ToolPolicyDecision.Ask;

			Assert.True(await Confirm(session));
			Assert.Equal("not yet", captured.Approval?.ValidateDecision?.Invoke());
		}

		[Fact]
		public async Task HookRejection_StillRunsTheInitializerAndOnRejected()
		{
			var initialized = 0;
			var rejected = 0;
			var tool = ToolTestContext.CreateTool("hook-denied",
				info => info.InitializedDecisions = ToolPolicyDecision.Disallow,
				approval: (Func<IToolExecutionContext, CancellationToken, Task<ToolApprovalContext?>>)((_, _) =>
				{
					initialized++;
					return Task.FromResult<ToolApprovalContext?>(new ToolApprovalContext
					{
						OnRejected = _ => rejected++
					});
				}));
			var session = ToolTestContext.Create(tool);
			session.Context.PolicyDecision = ToolPolicyDecision.Ask;

			Assert.False(await new ToolConfirmationService(new RejectingHooks(), new ToolRecomputeService(), new NoAdvisorExecution())
				.ConfirmAsync(session.Context, CancellationToken.None));

			Assert.Equal(1, initialized);
			Assert.Equal(1, rejected);
			Assert.Equal(ToolStatus.Rejected, session.Call.Status);
			Assert.Contains("hook says no", session.Call.ResultContent ?? string.Empty);
		}

		[Fact]
		public async Task UndeclaredDecision_DoesNotRunTheInitializer()
		{
			var initialized = 0;
			var sink = new FixedConfirmationSink(ToolApprovalResult.ApprovedOnce());
			var tool = ToolTestContext.CreateTool("undeclared",
				info => info.InitializedDecisions = ToolPolicyDecision.None,
				approval: (Func<IToolExecutionContext, CancellationToken, Task<ToolApprovalContext?>>)((_, _) =>
				{
					initialized++;
					return Task.FromResult<ToolApprovalContext?>(null);
				}));
			var session = ToolTestContext.Create(tool, confirmation: sink);
			session.Context.PolicyDecision = ToolPolicyDecision.Ask;

			Assert.True(await Confirm(session));
			Assert.Equal(0, initialized);
			Assert.Equal(1, sink.Calls);
		}

		private static Task<bool> Confirm(ToolTestContext.Session session) =>
			new ToolConfirmationService(new NoConfirmationHooks(), new ToolRecomputeService(), new NoAdvisorExecution())
				.ConfirmAsync(session.Context, CancellationToken.None);

		/// <summary>
		/// An advisor runner that never starts: these scenarios cover the confirmation stage alone.
		/// </summary>
		private sealed class NoAdvisorExecution : IToolAdvisorExecutionService
		{
			public IToolAdvisorSession? Begin(
				IToolExecutionContext ctx, ToolApprovalContext? approval, CancellationToken cancellationToken = default) =>
				null;
		}

		/// <summary>
		/// A hook point with no hooks: the stage falls back to its own decisions.
		/// </summary>
		private sealed class NoConfirmationHooks : IToolConfirmationHookExecutionService
		{
			public Task<bool> RunAsync(IToolExecutionContext ctx, CancellationToken ct = default) =>
				Task.FromResult(true);
		}

		private sealed class RejectingHooks : IToolConfirmationHookExecutionService
		{
			public Task<bool> RunAsync(IToolExecutionContext ctx, CancellationToken ct = default)
			{
				ctx.PolicyDecision = ToolPolicyDecision.Disallow;
				ctx.Call.Status = ToolStatus.Rejected;
				ctx.Call.AppendResultLine("hook says no");
				return Task.FromResult(false);
			}
		}

		private sealed class FixedConfirmationSink(ToolApprovalResult result) : IConfirmationSink
		{
			public int Calls { get; private set; }

			public Task<ToolApprovalResult> RequestAsync(
				IToolExecutionContext ctx, ToolApprovalContext? approval, CancellationToken ct)
			{
				Calls++;
				return Task.FromResult(result);
			}

			public bool IsPending(IToolExecutionContext ctx) => false;

			public bool TryResolve(IToolExecutionContext ctx, ToolApprovalResult result) => false;
		}

		private sealed class CancellingSink : IConfirmationSink
		{
			public Task<ToolApprovalResult> RequestAsync(
				IToolExecutionContext ctx, ToolApprovalContext? approval, CancellationToken ct) =>
				throw new OperationCanceledException();

			public bool IsPending(IToolExecutionContext ctx) => false;

			public bool TryResolve(IToolExecutionContext ctx, ToolApprovalResult result) => false;
		}

		private sealed class CapturingSink : IConfirmationSink
		{
			public ToolApprovalContext? Approval { get; private set; }

			public Task<ToolApprovalResult> RequestAsync(
				IToolExecutionContext ctx, ToolApprovalContext? approval, CancellationToken ct)
			{
				Approval = approval;
				return Task.FromResult(ToolApprovalResult.ApprovedOnce());
			}

			public bool IsPending(IToolExecutionContext ctx) => false;

			public bool TryResolve(IToolExecutionContext ctx, ToolApprovalResult result) => false;
		}

		private sealed class RecordingMemorization : IToolMemorizationService
		{
			public List<ToolApprovalResult> Consents { get; } = [];

			public void PushTaskAsyncScope()
			{
			}

			public void MemorizeConsent(Chat? chat, string toolName, ToolApprovalResult approval) =>
				Consents.Add(approval);

			public bool TryGetMemorizedDecision(Chat? chat, string toolName, out ToolPolicyDecision decision,
				out string? message)
			{
				decision = ToolPolicyDecision.None;
				message = null;
				return false;
			}

			public IEnumerable<MemorizedConsentInfo> GetMemorizedConsents(Chat? chat) => [];

			public bool ForgetConsent(Chat? chat, string toolName) => false;

			public void ClearConsents(Chat? chat)
			{
			}
		}
	}
}
