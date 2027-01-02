using LLMDesktopAssistant.Addons.Use;
using System.ComponentModel;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.Services.Agents;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Tools.Execution.Contexts;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Support;
using Material.Icons;

namespace LLMDesktopAssistant.Tools.Implementations.Addons
{
	/// <summary>
	/// The unified 'addon-use' tool: resolves a callable addon available to the calling agent through
	/// the registered <see cref="IAddonUseProvider"/> instances and delegates the use to the provider of its kind.
	/// </summary>
	[ToolModule(chatScoped: true)]
	public class AddonUseToolModule : ToolModule
	{
		/// <summary>
		/// The tool name.
		/// </summary>
		public const string ToolName = "addon-use";

		/// <summary>
		/// The description of the addon name argument.
		/// </summary>
		public const string NameArgumentDescription = "The addon name. Either qualified: 'skills/<name>' or 'memory/<name>'; " +
			"or an unambiguous bare addon name.";

		/// <summary>
		/// The tool description.
		/// </summary>
		public const string ToolDescription = "Uses a callable addon available to you: loads the body of a skill or the usage contract of a memory block. " +
			"Accepts a qualified name ('skills/<name>' or 'memory/<name>') or an unambiguous bare addon name.";

		/// <summary>
		/// The aliases of the tool.
		/// </summary>
		public static readonly ImmutableList<string> Aliases = ["skill-load", "skill-use", "memory-info", "memory-use", "Skill"];

		private readonly IAgentManagementService _agentManager;
		private readonly IAddonUseService _useService;

		/// <summary>
		/// Initializes a new instance of the <see cref="AddonUseToolModule"/> class.
		/// </summary>
		public AddonUseToolModule(IAgentManagementService agentManager, IAddonUseService useService)
		{
			_agentManager = agentManager;
			_useService = useService;

			AddTool(new ToolInitializationInfo
			{
				Executor = Execute,
				Recomputer = Recompute,
				IsFixed = true,
				Name = ToolName,
				Aliases = Aliases,
				Description = ToolDescription,
				NameKey = Locale.GetKey("tool.name.addon-use"),
				DescriptionKey = Locale.GetKey("tool.description.addon-use"),
				CategoryKey = Locale.GetKey("tool.category.addons"),
				CategoryIcon = MaterialIconKind.Puzzle,
				DefaultExpectedBehaviour = ToolBehaviour.None
			});
		}

		/// <summary>
		/// Applies the provider outcome to the tool call.
		/// </summary>
		public static void ApplyOutcome(IToolCall call, AddonUseOutcome outcome)
		{
			if (outcome.Icon is not null || outcome.StatusTitle is not null)
				call.SetStatus(outcome.Icon, outcome.StatusTitle);
			if (outcome.Content is not null)
				call.SetResult(outcome.Content);
			if (outcome.UseMarkdown is { } useMarkdown)
				call.UseMarkdown = useMarkdown;
		}

		private void Recompute(IToolExecutionContext ctx, string name,
			[SharedContext] out AddonUseContext useContext)
		{
			var agent = ctx is ChatToolExecutionContext chatContext
				? _agentManager.TryGetSenderAgentDescriptor(chatContext.Message)
				: null;
			useContext = new AddonUseContext
			{
				ToolContext = ctx,
				Agent = agent
			};
			var target = _useService.Resolve(useContext, name, out _);
			if (target is null)
			{
				ctx.Call.ExpectedBehaviour = ToolBehaviour.None;
				return;
			}

			ctx.Call.SetStatusTitle(target.Candidate.Name);
		}

		private async Task<ToolExecutionResult> Execute(
			[Description(NameArgumentDescription)]
			[MainArgument] string name,
			[SharedContext] AddonUseContext useContext,
			IToolExecutionContext ctx,
			CancellationToken cancellationToken = default)
		{
			var target = _useService.Resolve(useContext, name, out var error);
			if (target is null)
			{
				ctx.Call.SetStatus(MaterialIconKind.AlertCircle, $"**{name}**");
				ctx.Call.SetResult(error ?? $"Addon '{name}' is not available.");
				ctx.Call.UseMarkdown = true;
				return ToolExecutionResult.Failed;
			}

			var outcome = await _useService.UseAsync(useContext, target, cancellationToken);
			ApplyOutcome(ctx.Call, outcome);
			return outcome.Success ? ToolExecutionResult.Succeeded : ToolExecutionResult.Failed;
		}
	}
}
