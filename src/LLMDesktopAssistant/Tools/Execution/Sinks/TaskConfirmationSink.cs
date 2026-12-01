using LLMDesktopAssistant.Agents.Tasks;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Services.Agents;
using LLMDesktopAssistant.Tools.Consents;
using LLMDesktopAssistant.Tools.Execution.Domain;

namespace LLMDesktopAssistant.Tools.Execution.Sinks
{
	/// <summary>
	/// The agent-task world's confirmation surface: it surfaces the call on the task card, awaits the
	/// user's decision and memorizes it.
	/// </summary>
	/// <remarks>
	/// The task world owns its own memorization because it is the only owner of the triggered chat and the
	/// triggered message the "always" decision is persisted against. The shared confirmation stage sees
	/// no consent context on the task context, so nothing is memorized twice.
	/// </remarks>
	public sealed class TaskConfirmationSink(
		AgentTask task,
		IExecutionInfoStatusService? statusService,
		IToolMemorizationService memorization) : IConfirmationSink
	{
		/// <summary>
		/// The request the task card is showing, or <see langword="null"/>. The sink lives for one invocation,
		/// so a single field is enough.
		/// </summary>
		private AgentToolCallConfirmationRequest? _pending;
		/// <inheritdoc/>
		public async Task<ToolApprovalResult> RequestAsync(
			IToolExecutionContext ctx, ToolApprovalContext? approval, CancellationToken ct)
		{
			if (ctx.Call is not AgentToolCall call)
				return ToolApprovalResult.DeniedOnce(
					"The task confirmation surface requires an AgentToolCall.");

			using var confirmation = statusService?.WithConfirmation();

			var request = new AgentToolCallConfirmationRequest
			{
				ToolCall = call,
				UserConfirmationSource = new TaskCompletionSource<ToolApprovalResult>(
					TaskCreationOptions.RunContinuationsAsynchronously),
				ValidateDecision = approval?.ValidateDecision
			};

			task.ToolCallConfirmationRequests.Add(request);
			_pending = request;
			try
			{
				call.Status = ToolStatus.WaitingForApproval;
				var decision = await request.UserConfirmationSource.Task.WaitAsync(ct);
				Memorize(call.ToolName, decision);

				return decision;
			}
			finally
			{
				_pending = null;
				task.ToolCallConfirmationRequests.Remove(request);
			}
		}

		/// <inheritdoc/>
		public bool IsPending(IToolExecutionContext ctx) =>
			_pending is { UserConfirmationSource: { Task.IsCompleted: false } };

		/// <inheritdoc/>
		public bool TryResolve(IToolExecutionContext ctx, ToolApprovalResult result) =>
			_pending is { UserConfirmationSource: { } source } && source.TrySetResult(result);

		private void Memorize(string toolName, ToolApprovalResult approval)
		{
			var chat = task.LaunchParameters.TriggeredChat;
			memorization.MemorizeConsent(chat, toolName, approval);

			if (approval.Memorization == ToolApprovalMemorization.Always && chat is not null)
				MemorizeAlwaysInToolset(chat, toolName, approval.Approved);
		}

		/// <summary>
		/// Persists an "always" decision into the triggered message's sender agent toolset.
		/// </summary>
		/// <param name="chat">The triggered chat.</param>
		/// <param name="toolName">The tool name.</param>
		/// <param name="approved">Whether the tool is always approved or always disallowed.</param>
		private void MemorizeAlwaysInToolset(Chat chat, string toolName, bool approved)
		{
			var senderAgentId = (task.LaunchParameters.TriggeredMessage as AssistantMessage)?.SenderAgentId;
			if (senderAgentId is null)
				return;

			var agentManager = chat.Services.GetService<IAgentManagementService>();
			var chatSettings = chat.Services.GetService<IChatSettingsService>();
			if (agentManager is null || chatSettings is null)
				return;

			var agent = agentManager.TryGetAgentDescriptor(senderAgentId.Value);
			if (agent is not null)
				ToolConsentPersister.MemorizeAlways(agent, chatSettings, toolName, approved);
			// TODO: Handle the case where the agent is not found - show the error to user in UI.
		}
	}
}
