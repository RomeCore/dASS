using System.Collections.Immutable;
using System.Text.Json.Nodes;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Scripting;
using LLMDesktopAssistant.Tools.Execution.Contexts;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Executors;
using LLMDesktopAssistant.Tools.Specifiers;
using RCLargeLanguageModels.Tools;

namespace LLMDesktopAssistant.Tools
{
	/// <summary>
	/// The chat world's tool descriptor. It carries its six executors - built once from the module's
	/// methods - so a chat tool can run in an agent task by handing this descriptor over unchanged.
	/// </summary>
	public class ToolInfo : ScriptableAddonBase<ToolInfo, ToolChange>, IToolDescriptor
	{
		private JsonObject? _argumentSchema;
		/// <summary>
		/// The JSON schema of the arguments the model sees: a projection of <see cref="Arguments"/>, built
		/// on first read and cached, so the two can never disagree.
		/// </summary>
		public JsonObject ArgumentSchema => _argumentSchema ??= Arguments.ToSchema();

		/// <summary>
		/// The arguments of the tool: the single description the model-facing schema, the slash-command
		/// format and the specifier dialect all read.
		/// </summary>
		public ToolArgumentsDescriptor Arguments
		{
			get => field;
			set
			{
				if (!SetProperty(ref field, value))
					return;

				_argumentSchema = null;
				RaisePropertyChanged(nameof(ArgumentSchema));
			}
		} = ToolArgumentsDescriptor.Empty;

		/// <summary>
		/// Whether the tool result can be compacted by the context checkpoint machinery.
		/// </summary>
		public bool CanBeCompacted
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// A JSON object that defines the schema of the structured output for the tool.
		/// Can be null if tool does not produces structured output.
		/// </summary>
		public JsonObject? OutputSchema
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// Gets a <see cref="FunctionTool"/> instance that represents this tool.
		/// Used for API registration purposes; it cannot be executed directly.
		/// </summary>
		public FunctionTool NativeTool => new(Name, Description, ArgumentSchema,
			(_, _) => throw new NotSupportedException(
				"This function tool is not meant to be executed directly. Use the main executor instead."));

		private IToolMainExecutor? _main;
		/// <summary>
		/// The main executor. Always present: a tool without a bound executor reports the broken addon
		/// instead of throwing.
		/// </summary>
		public IToolMainExecutor Main
		{
			get => _main ??= DelegateMainExecutor.FromResult((_, ctx, _) =>
			{
				ctx.Call.ResultContent = $"Tool '{Name}' has no executor (it is probably a broken addon file).";
				return ToolExecutionResult.Failed;
			});
			set => SetProperty(ref _main, value);
		}

		private IToolPreviewExecutor? _preview;
		/// <summary>
		/// The preview executor, or <see langword="null"/> when the tool has no preview.
		/// </summary>
		public IToolPreviewExecutor? Preview
		{
			get => _preview;
			set => SetProperty(ref _preview, value);
		}

		private IToolStreamingAnalyzer? _streaming;
		/// <summary>
		/// The streaming analyzer, or <see langword="null"/> when partial arguments are not analysed.
		/// </summary>
		public IToolStreamingAnalyzer? Streaming
		{
			get => _streaming;
			set => SetProperty(ref _streaming, value);
		}

		private IToolSpecifierAnalyzer? _specifier;
		/// <summary>
		/// The specifier analyzer, or <see langword="null"/> when the tool declares no specifiers.
		/// </summary>
		public IToolSpecifierAnalyzer? Specifier
		{
			get => _specifier;
			set => SetProperty(ref _specifier, value);
		}

		private IToolSynchronizationAnalyzer? _syncAnalyzer;
		/// <summary>
		/// The synchronization analyzer that derives per-invocation keys from the arguments, or
		/// <see langword="null"/> when only the static keys apply.
		/// </summary>
		public IToolSynchronizationAnalyzer? SyncAnalyzer
		{
			get => _syncAnalyzer;
			set => SetProperty(ref _syncAnalyzer, value);
		}

		private IToolApprovalInitializer? _approval;
		/// <summary>
		/// The tool's approval initializer, or <see langword="null"/> when the tool contributes nothing to
		/// the confirmation.
		/// </summary>
		public IToolApprovalInitializer? Approval
		{
			get => _approval;
			set => SetProperty(ref _approval, value);
		}

		private IToolArgumentsRecomputer? _recomputer;
		/// <summary>
		/// Rebuilds the argument-derived presentation on every argument change, or <see langword="null"/>.
		/// </summary>
		public IToolArgumentsRecomputer? Recomputer
		{
			get => _recomputer;
			set => SetProperty(ref _recomputer, value);
		}

		private IToolExecutionContextFactory? _contextFactory;
		/// <summary>
		/// Creates the context for this tool's home scope. Stamped on the per-chat clone before the
		/// addon is frozen.
		/// </summary>
		public IToolExecutionContextFactory? ContextFactory
		{
			get => _contextFactory;
			set => SetProperty(ref _contextFactory, value);
		}

		/// <summary>
		/// The behaviour used when no capability computed one for an invocation.
		/// </summary>
		public ToolBehaviour DefaultExpectedBehaviour
		{
			get => field;
			set
			{
				if (!SetProperty(ref field, value))
					return;

				// The envelope is the default until the tool declares its own; a narrower envelope would
				// leave the card with nothing to toggle for the flags it omits.
				if (PossibleBehaviour == ToolBehaviour.None)
					PossibleBehaviour = value;
			}
		}

		/// <summary>
		/// The envelope of behaviours the tool may exhibit at all: the set the addon card offers to
		/// auto-approve or disallow.
		/// </summary>
		/// <remarks>
		/// This is not the value the gate uses - that is <see cref="DefaultExpectedBehaviour"/> or what a
		/// recomputer computes. A tool that declares only the default gets it as the envelope.
		/// </remarks>
		public ToolBehaviour PossibleBehaviour
		{
			get => field;
			set => SetProperty(ref field, value);
		} = ToolBehaviour.None;

		/// <summary>
		/// Which decisions the tool's approval initializer runs for.
		/// </summary>
		public ToolPolicyDecision InitializedDecisions
		{
			get => field;
			set => SetProperty(ref field, value);
		}

		private ToolApprovalLevel? _approvalLevel;
		/// <summary>
		/// A value indicating whether the tool requires user confirmation before execution.
		/// By default, uses the agent's default approval level.
		/// </summary>
		public ToolApprovalLevel? ApprovalLevel
		{
			get => _approvalLevel;
			set => SetProperty(ref _approvalLevel, value);
		}

		ToolApprovalLevel IToolDescriptor.ApprovalLevel => ApprovalLevel ?? ToolApprovalLevel.PolicyBased;

		private ToolPolicyMask? _policyMask;
		/// <summary>
		/// The individual policy mask that overrides the agent's policy for this tool.
		/// <see cref="ToolPolicyMask.DisallowedBehaviours"/> always disallow the tool,
		/// <see cref="ToolPolicyMask.AutoApproveBehaviours"/> always approve it.
		/// Applied only for policy-based approval levels.
		/// </summary>
		public ToolPolicyMask? PolicyMask
		{
			get => _policyMask;
			set => SetProperty(ref _policyMask, value);
		}

		private ImmutableList<ToolSyncKey> _staticSyncKeys = [];
		/// <summary>
		/// Tool-wide synchronization keys, claimed by every invocation of the tool.
		/// </summary>
		public ImmutableList<ToolSyncKey> StaticSyncKeys
		{
			get => _staticSyncKeys;
			set => SetProperty(ref _staticSyncKeys, value);
		}

		private ToolAdvisorConfig? _advisor;
		/// <summary>
		/// The effective advisor configuration of this clone. The toolset collector stamps the per-tool
		/// override first and merges the toolset defaults into it, so the descriptor carries one resolved
		/// configuration and never a settings object.
		/// </summary>
		public ToolAdvisorConfig? Advisor
		{
			get => _advisor;
			set => SetProperty(ref _advisor, value);
		}

		/// <inheritdoc/>
		ToolAdvisorConfig? IToolDescriptor.Advisor => Advisor;

		private SpecifierBehaviourUnionMode? _specifierUnionMode;
		/// <summary>
		/// The specifier behaviour union mode of the tool.
		/// Null indicates that the default mode (<see cref="SpecifierBehaviourUnionMode.CombineSoft"/>) is used.
		/// </summary>
		public SpecifierBehaviourUnionMode? SpecifierUnionMode
		{
			get => _specifierUnionMode;
			set => SetProperty(ref _specifierUnionMode, value);
		}

		private SpecifierAggregationMode _specifierAggregationMode = SpecifierAggregationMode.Prioritized;
		/// <summary>
		/// The specifier aggregation mode of the tool.
		/// </summary>
		public SpecifierAggregationMode SpecifierAggregationMode
		{
			get => _specifierAggregationMode;
			set => SetProperty(ref _specifierAggregationMode, value);
		}

		private ImmutableList<ToolSpecifierRule> _specifiers = [];
		/// <summary>
		/// The specifier rules of the tool.
		/// </summary>
		public ImmutableList<ToolSpecifierRule> Specifiers
		{
			get => _specifiers;
			set => SetProperty(ref _specifiers, value);
		}

		/// <summary>
		/// The source of the tool. Defaults to "native".
		/// </summary>
		public ToolSource ToolSource
		{
			get; 
			set => SetProperty(ref field, value);
		} = ToolSource.Native;
		ToolSource IToolDescriptor.Source => ToolSource;

		/// <summary>
		/// Creates a new instance of the <see cref="ToolInfo"/> class with the specified executor and initialization information.
		/// </summary>
		/// <param name="info">The initialization information for the tool. This includes various properties such as name, description, and category.</param>
		/// <returns>The newly created, frozen <see cref="ToolInfo"/> instance.</returns>
		/// <exception cref="InvalidOperationException">Thrown when the description getter is not provided in the initialization information.</exception>
		public static ToolInfo Create(ToolInitializationInfo info)
		{
			ToolName.EnsureValid(info.Name);

			if (info.DescriptionGetter == null)
				throw new InvalidOperationException(
					$"Description of the {nameof(ToolInitializationInfo)} must be set before tool creation.");

			var arguments = ToolMethodBinder.DescribeArguments(info.Executor, info.ModifyArgumentSchema);

			var main = ToolMethodBinder.BindMain(info.Executor.Target, info.Executor.Method);
			var preview = info.PreviewExecutor is { } previewDelegate
				? ToolMethodBinder.BindPreview(previewDelegate.Target, previewDelegate.Method, arguments)
				: null;
			var streaming = info.StreamingAnalyzer is { } streamingDelegate
				? ToolMethodBinder.BindStreaming(streamingDelegate.Target, streamingDelegate.Method, arguments)
				: null;
			// A tool gets a specifier analyzer for free: the descriptor already knows which arguments a rule
			// can name and which dialect each one takes. A handwritten one overrides it when the value a
			// rule must see is not the raw argument (the shell splits a compound command).
			var specifier = info.SpecifierAnalyzer is { } specifierDelegate
				? ToolMethodBinder.BindSpecifier(specifierDelegate.Target, specifierDelegate.Method, arguments)
				: arguments.HasSpecifierTargets ? GeneratedSpecifierAnalyzer.Instance : null;
			var syncAnalyzer = info.SyncAnalyzer is { } syncDelegate
				? ToolMethodBinder.BindSyncAnalyzer(syncDelegate.Target, syncDelegate.Method, arguments)
				: null;
			var approval = info.Approval is { } approvalDelegate
				? ToolMethodBinder.BindApproval(approvalDelegate.Target, approvalDelegate.Method, arguments)
				: null;
			var recomputer = info.Recomputer is { } recomputeDelegate
				? ToolMethodBinder.BindRecomputer(recomputeDelegate.Target, recomputeDelegate.Method, arguments)
				: null;

			var tool = info.Clone();

			tool.Arguments = arguments;
			tool.Main = main;
			tool.Preview = preview;
			tool.Streaming = streaming;
			tool.Specifier = specifier;
			tool.SyncAnalyzer = syncAnalyzer;
			tool.Approval = approval;
			tool.Recomputer = recomputer;

			// A tool that claims to decide Ask/Disallow itself without providing the surface is an authoring
			// error. Preview may widen the mask later, so the confirmation service keeps its runtime check.
			if ((tool.InitializedDecisions & ToolPolicyDecision.All) != 0 && tool.Approval is null)
			{
				throw new InvalidOperationException(
					$"Tool '{tool.Name}' declares InitializedDecisions = {tool.InitializedDecisions} " +
					$"but provides no approval provider.");
			}

			tool.Freeze();

			return tool;
		}
	}
}
