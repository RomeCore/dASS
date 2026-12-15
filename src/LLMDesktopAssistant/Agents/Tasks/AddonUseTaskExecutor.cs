using LLMDesktopAssistant.Addons.Use;
using System.ComponentModel;
using LLMDesktopAssistant.Tools;
using LLMDesktopAssistant.Tools.Execution.Contexts;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Support;
using LLMDesktopAssistant.Tools.Implementations.Addons;
using Material.Icons;

namespace LLMDesktopAssistant.Agents.Tasks
{
	/// <summary>
	/// Builds the task-world variant of <c>addon-use</c>: it resolves the task's skills and memory blocks
	/// instead of the chat agent's sets.
	/// </summary>
	internal sealed class AddonUseTaskExecutor(
		IAddonUseService useService,
		ImmutableList<AgentSkill> skills,
		ImmutableList<TaskMemoryBlock> memoryBlocks)
	{
		/// <summary>
		/// Creates the task-world addon-use tool descriptor.
		/// </summary>
		public ToolInfo CreateTool() => ToolInfo.Create(new ToolInitializationInfo
		{
			Executor = Execute,
			Recomputer = Recompute,
			Name = AddonUseToolModule.ToolName,
			Aliases = AddonUseToolModule.Aliases,
			Description = AddonUseToolModule.ToolDescription,
			DefaultExpectedBehaviour = ToolBehaviour.None
		});

		private void Recompute(IToolExecutionContext ctx, string name)
		{
			var target = useService.Resolve(BuildContext(ctx), name, out _);
			if (target is null)
			{
				ctx.Call.ExpectedBehaviour = ToolBehaviour.None;
				return;
			}

			ctx.Call.SetStatusTitle(target.Candidate.Name);
		}

		private async Task<ToolExecutionResult> Execute(
			[Description(AddonUseToolModule.NameArgumentDescription)]
			[MainArgument] string name,
			IToolExecutionContext ctx,
			CancellationToken cancellationToken = default)
		{
			var context = BuildContext(ctx);
			var target = useService.Resolve(context, name, out var error);
			if (target is null)
			{
				ctx.Call.SetStatus(MaterialIconKind.AlertCircle, $"**{name}**");
				ctx.Call.SetResult(error ?? $"Addon '{name}' is not available.");
				ctx.Call.UseMarkdown = true;
				return ToolExecutionResult.Failed;
			}

			var outcome = await useService.UseAsync(context, target, cancellationToken);
			AddonUseToolModule.ApplyOutcome(ctx.Call, outcome);
			return outcome.Success ? ToolExecutionResult.Succeeded : ToolExecutionResult.Failed;
		}

		private AddonUseContext BuildContext(IToolExecutionContext ctx) => new()
		{
			ToolContext = ctx,
			IsTask = true,
			TaskSkills = skills,
			TaskMemoryBlocks = memoryBlocks
		};
	}
}
