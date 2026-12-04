using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents.Tasks;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Settings;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Prompting;
using LLMDesktopAssistant.Providers;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Tools.Execution.Services
{
	/// <summary>
	/// The agentic advisor: one short agent task that reads the pending call and recommends a decision.
	/// </summary>
	/// <remarks>
	/// The advisor is an ordinary agent task with three read-only filesystem tools and a hard budget, not a
	/// second pipeline: it cannot execute the tool it reviews, cannot write anything and cannot ask the user
	/// anything. The prompt is a message template - a static system instruction and a user message carrying
	/// everything that varies with the call.
	/// </remarks>
	[ChatService(typeof(IToolApprovalAdvisor))]
	public sealed class ToolApprovalAdvisor(
		Chat chat,
		IChatSettingsService chatSettings,
		IModelManager modelManager,
		ITemplateLibraryAccessor templates,
		IAgentTaskExecutor agentTaskExecutor,
		IAddonSetCollector<ToolInfo> toolset,
		IWorkingDirectoryAccessService workingDirectory) : IToolApprovalAdvisor
	{
		/// <summary>
		/// The tools the advisor may read with. Anything else would let it act instead of advise.
		/// </summary>
		private static readonly string[] readToolNames = ["fs-read_entry", "fs-glob", "fs-grep"];

		/// <summary>
		/// The serializer for the fragments the advisor reads: indented, so a schema stays legible.
		/// </summary>
		private static readonly JsonSerializerOptions indentedJson = new(JsonSerializationOpts.UnsafeEscaping)
		{
			WriteIndented = true
		};

		/// <inheritdoc/>
		public async Task<ToolApprovalAdvice> AdviseAsync(
			IToolExecutionContext ctx, ToolApprovalContext? approval, CancellationToken cancellationToken = default)
		{
			var modelName = chatSettings.Settings.Models.GetEffectiveSelection().Resolve(ModelRole.Advisor);
			if (string.IsNullOrWhiteSpace(modelName))
				throw new InvalidOperationException(
					"The advisor model is not configured. Select an advisor model or a chat model in the chat settings.");

			var model = modelManager.TryGetModel(modelName)
				?? throw new InvalidOperationException($"The advisor model '{modelName}' is not available.");

			var messages = templates.GetMessagesTemplate("advisor_prompt").RenderToAgent(new
			{
				tool_name = ctx.Descriptor.Name,
				tool_description = ctx.Descriptor.Description,
				arguments = (ctx.Arguments.Effective ?? new JsonObject())
					.ToJsonString(JsonSerializationOpts.UnsafeEscaping),
				argument_schema = ctx.Descriptor.ArgumentSchema.ToJsonString(indentedJson),
				expected_behaviour = (ctx.Call.ExpectedBehaviour ?? ctx.Descriptor.DefaultExpectedBehaviour).ToString(),
				status_title = ctx.Call.StatusTitle,
				policy_reason = ctx.Call.PolicyReason?.Message,
				working_directory = workingDirectory.GetWorkingDirectory(),
				data_schema = approval?.RequestedDataSchema?.ToJsonString(indentedJson),
				extra_prompt = ctx.Descriptor.Advisor?.ExtraPrompt
			});

			var task = agentTaskExecutor.Execute(new AgentTaskLaunchParameters
			{
				TaskName = LocalizationManager.LocalizeStatic("tool.advisor.task"),
				Source = AgentTaskLaunchSource.Internal,
				SourceId = ToolAdvisorExecutionService.SourceId,
				Hidden = true,
				TriggeredChat = chat,
				Model = model,
				Tools = ResolveReadTools(),
				MaxToolCalls = 9,
				MaxToolRounds = 3,
				TimeOut = TimeSpan.FromSeconds(30),
				AutoApproveBehaviours = ToolBehaviour.All,
				SkipToolSynchronization = true,
				InitialMessages = [.. messages]
			}, cancellationToken);

			await task;

			return ParseAdvice(task.LastGeneratedContent, approval);
		}

		/// <summary>
		/// Collects the read-only tools that exist in the chat's tool surface; a missing one is skipped, and the
		/// advisor still answers from the prompt alone.
		/// </summary>
		/// <returns>The tools the advisor may call.</returns>
		private ImmutableList<IToolDescriptor> ResolveReadTools()
		{
			var available = toolset.GetAvailableAddons();

			return [.. readToolNames.Select(available.GetByName).OfType<IToolDescriptor>()];
		}

		/// <summary>
		/// Parses the advisor's answer.
		/// </summary>
		/// <param name="content">The last message the advisor produced.</param>
		/// <param name="approval">The tool's approval surface, or <see langword="null"/>.</param>
		/// <returns>The advice.</returns>
		/// <remarks>
		/// There is no schema and no field-by-field validation: an unknown or missing decision is a failure,
		/// because a verdict without a decision cannot be shown, while an optional field that does not fit is
		/// dropped instead of failing the whole analysis.
		/// </remarks>
		private static ToolApprovalAdvice ParseAdvice(string? content, ToolApprovalContext? approval)
		{
			if (string.IsNullOrWhiteSpace(content))
				throw new InvalidOperationException("The advisor returned an empty response.");

			var text = MarkdownCodeBlockExtractor.TryExtract(content ?? string.Empty);

			JsonObject root;
			try
			{
				root = JsonNode.Parse(text) as JsonObject
					?? throw new InvalidOperationException("The advisor returned a response that is not a JSON object.");
			}
			catch (JsonException ex)
			{
				throw new InvalidOperationException($"The advisor returned invalid JSON: {ex.Message}", ex);
			}

			var decisionName = ReadString(root, "decision");
			var decision = decisionName?.Trim().ToLowerInvariant() switch
			{
				"allow" => ToolPolicyDecision.Approve,
				"ask" => ToolPolicyDecision.Ask,
				"reject" => ToolPolicyDecision.Disallow,
				null => throw new InvalidOperationException("The advisor's response has no decision."),
				_ => throw new InvalidOperationException($"The advisor returned an unknown decision '{decisionName}'.")
			};

			return new ToolApprovalAdvice
			{
				Decision = decision,
				UserFacingNotes = ReadString(root, "user_notes"),
				ModelFacingNotes = ReadString(root, "model_notes"),
				Arguments = root["arguments"] as JsonObject,
				ArgumentsOverrideModelIntent = root["arguments_overrides_models_intent"] is JsonValue overrides &&
					overrides.TryGetValue<bool>(out var value) && value,
				Data = approval?.RequestedDataSchema is null ? null : root["data"]?.DeepClone()
			};
		}

		/// <summary>
		/// Reads an optional string field, treating a non-string value as absent.
		/// </summary>
		/// <param name="root">The advisor's answer.</param>
		/// <param name="name">The field name.</param>
		/// <returns>The value, or <see langword="null"/>.</returns>
		private static string? ReadString(JsonObject root, string name) =>
			root[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text)
				? text.Trim()
				: null;
	}
}
