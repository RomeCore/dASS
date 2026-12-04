using System.Collections.Immutable;
using System.Reflection;
using System.Text.Json.Nodes;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Specifiers;
using LLMDesktopAssistant.Utils.Attachments;
using RCLargeLanguageModels.Json;
using RCLargeLanguageModels.Json.Schema;
using RCLargeLanguageModels.Messages.Attachments;
using RCLargeLanguageModels.Tools;
using Serilog;
using IToolCall = LLMDesktopAssistant.Tools.Execution.Domain.IToolCall;

namespace LLMDesktopAssistant.Tools.Execution.Executors
{
	/// <summary>
	/// Builds the six carried executors from ordinary methods. This is the single authoring binder: the
	/// old <c>ToolExecutorCreator</c>, <c>PreviewToolExecutorCreator</c>,
	/// <c>StreamingToolArgumentAnalyzerCreator</c> and <c>SpecifierToolAnalyzerCreator</c> families all
	/// collapse onto it.
	/// </summary>
	/// <remarks>
	/// The argument schema and the parameter metadata are built once from the main method and reused by
	/// the other capabilities, so a preview or specifier method sees the same defaults and conversions
	/// as the main one. Special parameters are recognised by type and attribute:
	/// <list type="bullet">
	/// <item><description><see cref="IToolExecutionContext"/> - the invocation context;</description></item>
	/// <item><description><see cref="IToolCall"/> - the call, as a shorthand for <c>ctx.Call</c>;</description></item>
	/// <item><description><c>[OriginalArgs] JsonNode</c> - the raw argument node;</description></item>
	/// <item><description><c>[SharedContext]</c> - the tool's own channel between stages;</description></item>
	/// <item><description><see cref="CancellationToken"/> - where the capability is asynchronous;</description></item>
	/// <item><description><see cref="Specifier"/> - only in a specifier analyzer;</description></item>
	/// <item><description><c>[Inject]</c> - resolved from <see cref="IToolExecutionContext.Services"/>;</description></item>
	/// <item><description>everything else - a JSON argument.</description></item>
	/// </list>
	/// </remarks>
	public static class ToolMethodBinder
	{
		/// <summary>
		/// Describes the arguments of the main method: the single description every consumer reads,
		/// with the model-facing schema generated from it.
		/// </summary>
		/// <param name="executor">The main method delegate.</param>
		/// <param name="modifySchema">The tool's per-argument schema hook, or <see langword="null"/>.</param>
		/// <returns>The argument descriptors of the tool.</returns>
		public static ToolArgumentsDescriptor DescribeArguments(Delegate executor,
			Action<string, JsonObject>? modifySchema = null)
		{
			ArgumentNullException.ThrowIfNull(executor);
			return DescribeArguments(executor.Target, executor.Method, modifySchema);
		}

		/// <summary>
		/// Describes the arguments of the main method: the single description every consumer reads,
		/// with the model-facing schema generated from it.
		/// </summary>
		/// <param name="target">The instance the method is invoked on, or <see langword="null"/> for a static method.</param>
		/// <param name="method">The main tool method.</param>
		/// <param name="modifySchema">The tool's per-argument schema hook, or <see langword="null"/>.</param>
		/// <returns>The argument descriptors of the tool.</returns>
		public static ToolArgumentsDescriptor DescribeArguments(object? target, MethodInfo method,
			Action<string, JsonObject>? modifySchema = null)
		{
			var binder = new Binder(target, method, ToolMethodCapability.Main, null);
			return binder.DescribeArguments(modifySchema);
		}

		/// <summary>
		/// Builds the JSON argument schema of the main method.
		/// </summary>
		/// <param name="executor">The main method delegate.</param>
		/// <returns>The argument schema.</returns>
		public static JsonObject BuildArgumentSchema(Delegate executor) => DescribeArguments(executor).ToSchema();

		/// <summary>
		/// Binds the main executor.
		/// </summary>
		/// <param name="target">The instance the method is invoked on, or <see langword="null"/> for a static method.</param>
		/// <param name="method">The main method.</param>
		/// <returns>The main executor.</returns>
		public static IToolMainExecutor BindMain(object? target, MethodInfo method)
		{
			var binder = new Binder(target, method, ToolMethodCapability.Main, null);
			return new DelegateMainExecutor(async (args, ctx, ct) =>
			{
				var value = binder.Invoke(args, ctx, ct, null);
				return await MapMain(value, ctx);
			});
		}

		/// <summary>
		/// Binds the preview executor.
		/// </summary>
		/// <param name="target">The instance the method is invoked on, or <see langword="null"/> for a static method.</param>
		/// <param name="method">The preview method.</param>
		/// <param name="mainArguments">The main method's arguments, when available, so names and defaults stay shared.</param>
		/// <returns>The preview executor.</returns>
		public static IToolPreviewExecutor BindPreview(object? target, MethodInfo method,
			ToolArgumentsDescriptor? mainArguments = null)
		{
			var binder = new Binder(target, method, ToolMethodCapability.Preview, mainArguments);
			return new PreviewAdapter(async (args, ctx, ct) =>
			{
				var value = binder.Invoke(args, ctx, ct, null);
				return await MapPreview(value);
			});
		}

		/// <summary>
		/// Binds the streaming analyzer.
		/// </summary>
		/// <param name="target">The instance the method is invoked on, or <see langword="null"/> for a static method.</param>
		/// <param name="method">The streaming analyzer method.</param>
		/// <param name="mainArguments">The main method's arguments, when available, so names and defaults stay shared.</param>
		/// <returns>The streaming analyzer.</returns>
		public static IToolStreamingAnalyzer BindStreaming(object? target, MethodInfo method,
			ToolArgumentsDescriptor? mainArguments = null)
		{
			var binder = new Binder(target, method, ToolMethodCapability.Streaming, mainArguments);
			return new StreamingAdapter((args, ctx) =>
			{
				try
				{
					return MapStreaming(binder.Invoke(args, ctx, default, null));
				}
				catch (Exception ex)
				{
					// Partial arguments are expected to be unparseable or incomplete; a streaming analyzer
					// must never break the run because of one bad update.
					Log.Debug(ex, "Streaming analysis failed for tool '{ToolName}'.", ctx.Call.ToolName);
					return StreamingToolAnalysisResult.Continue;
				}
			});
		}

		/// <summary>
		/// Binds the specifier analyzer.
		/// </summary>
		/// <param name="target">The instance the method is invoked on, or <see langword="null"/> for a static method.</param>
		/// <param name="method">The specifier analyzer method.</param>
		/// <param name="mainArguments">The main method's arguments, when available, so names and defaults stay shared.</param>
		/// <returns>The specifier analyzer.</returns>
		public static IToolSpecifierAnalyzer BindSpecifier(object? target, MethodInfo method,
			ToolArgumentsDescriptor? mainArguments = null)
		{
			var binder = new Binder(target, method, ToolMethodCapability.Specifier, mainArguments);
			return new SpecifierAdapter((specifier, args, ctx) =>
			{
				var value = binder.Invoke(args, ctx, default, specifier);
				return value switch
				{
					SpecifierMatchResult result => result,
					null => SpecifierMatchResult.NoMatch,
					_ => throw new ArgumentException(
						$"Specifier analyzer returned an unsupported type: {value.GetType()}.")
				};
			});
		}

		/// <summary>
		/// Binds the synchronization analyzer.
		/// </summary>
		/// <param name="target">The instance the method is invoked on, or <see langword="null"/> for a static method.</param>
		/// <param name="method">The synchronization analyzer method.</param>
		/// <param name="mainArguments">The main method's arguments, when available, so names and defaults stay shared.</param>
		/// <returns>The synchronization analyzer.</returns>
		public static IToolSynchronizationAnalyzer BindSyncAnalyzer(object? target, MethodInfo method,
			ToolArgumentsDescriptor? mainArguments = null)
		{
			var binder = new Binder(target, method, ToolMethodCapability.Sync, mainArguments);
			return new SyncAdapter((args, ctx) =>
			{
				var value = binder.Invoke(args, ctx, default, null);
				return value switch
				{
					IEnumerable<ToolSyncKey> keys => [.. keys],
					null => [],
					_ => throw new ArgumentException(
						$"Synchronization analyzer returned an unsupported type: {value.GetType()}.")
				};
			});
		}

		/// <summary>
		/// Binds the approval initializer.
		/// </summary>
		/// <param name="target">The instance the method is invoked on, or <see langword="null"/> for a static method.</param>
		/// <param name="method">The approval method.</param>
		/// <param name="mainArguments">The main method's arguments, when available, so names and defaults stay shared.</param>
		/// <returns>The approval initializer.</returns>
		public static IToolApprovalInitializer BindApproval(object? target, MethodInfo method,
			ToolArgumentsDescriptor? mainArguments = null)
		{
			var binder = new Binder(target, method, ToolMethodCapability.Approval, mainArguments);
			return new ApprovalAdapter(async (args, ctx, ct) =>
			{
				var value = binder.Invoke(args, ctx, ct, null);
				return value switch
				{
					Task<ToolApprovalContext> task => await task,
					ToolApprovalContext context => context,
					null => null,
					_ => throw new ArgumentException(
						$"Approval initializer returned an unsupported type: {value.GetType()}.")
				};
			});
		}

		private static async Task<ToolExecutionResult> MapMain(object? value, IToolExecutionContext ctx)
		{
			switch (value)
			{
				case Task<ToolExecutionResult> task:
					return await task;

				case ToolExecutionResult result:
					return result;

				case Task<ToolResult> task:
					return MapToolResult(await task, ctx);

				case ToolResult result:
					return MapToolResult(result, ctx);

				case Task<object> task:
					return await MapMain(await task, ctx);

				case Task<string> task:
					ctx.Call.ResultContent = await task;
					return ToolExecutionResult.Succeeded;

				case string content:
					ctx.Call.ResultContent = content;
					return ToolExecutionResult.Succeeded;

				case Task task:
					await task;
					return ToolExecutionResult.Succeeded;

				case null:
					return ToolExecutionResult.Succeeded;

				default:
					throw new ArgumentException($"Unsupported tool return type: {value.GetType()}.");
			}
		}

		private static ToolExecutionResult MapToolResult(ToolResult result, IToolExecutionContext ctx)
		{
			ctx.Call.ResultContent = result.Content;
			foreach (var attachment in result.Attachments)
				ProjectAttachment(ctx.Call, attachment);

			return result.Status == ToolResultStatus.Success
				? ToolExecutionResult.Succeeded
				: ToolExecutionResult.Failed;
		}

		/// <summary>
		/// Projects a native RCLLM attachment into the call. The wrapped attachment keeps its subtype and
		/// source; the call turns it into the invoking world's native form.
		/// </summary>
		/// <param name="call">The call to add the attachment to.</param>
		/// <param name="attachment">The native attachment.</param>
		private static void ProjectAttachment(IToolCall call, IAttachment attachment)
		{
			switch (attachment)
			{
				case IImageAttachment or IAudioAttachment or IVideoAttachment:
					call.AddAttachment(new ChatNativeAttachment(attachment));
					break;
			}
		}

		private static async Task<PreviewToolExecutionResult> MapPreview(object? value)
		{
			switch (value)
			{
				case Task<PreviewToolExecutionResult> task:
					return await task;

				case PreviewToolExecutionResult result:
					return result;

				case Task task:
					await task;
					return PreviewToolExecutionResult.Continue;

				case null:
					return PreviewToolExecutionResult.Continue;

				default:
					throw new ArgumentException($"Unsupported preview return type: {value.GetType()}.");
			}
		}

		private static StreamingToolAnalysisResult MapStreaming(object? value) => value switch
		{
			StreamingToolAnalysisResult result => result,
			null => StreamingToolAnalysisResult.Continue,
			_ => throw new ArgumentException($"Unsupported streaming return type: {value.GetType()}.")
		};

		private sealed class PreviewAdapter(
			Func<JsonNode?, IToolExecutionContext, CancellationToken, Task<PreviewToolExecutionResult>> preview)
			: IToolPreviewExecutor
		{
			public Task<PreviewToolExecutionResult> PreviewAsync(JsonNode? args, IToolExecutionContext ctx,
				CancellationToken ct) => preview(args, ctx, ct);
		}

		/// <summary>
		/// Binds the argument recomputer.
		/// </summary>
		/// <param name="target">The instance the method is invoked on, or <see langword="null"/> for a static method.</param>
		/// <param name="method">The recomputation method.</param>
		/// <param name="mainArguments">The main method's arguments, when available, so names and defaults stay shared.</param>
		/// <returns>The recomputer.</returns>
		public static IToolArgumentsRecomputer BindRecomputer(object? target, MethodInfo method,
			ToolArgumentsDescriptor? mainArguments = null)
		{
			var binder = new Binder(target, method, ToolMethodCapability.Recomputer, mainArguments);
			return new RecomputerAdapter(async (args, ctx, ct) =>
			{
				if (binder.Invoke(args, ctx, ct, null) is Task task)
					await task;
			});
		}

		private sealed class RecomputerAdapter(
			Func<JsonNode?, IToolExecutionContext, CancellationToken, Task> recompute)
			: IToolArgumentsRecomputer
		{
			public Task RecomputeAsync(IToolExecutionContext ctx, CancellationToken ct) =>
				recompute(ctx.Arguments.Effective, ctx, ct);
		}

		private sealed class StreamingAdapter(
			Func<JsonNode?, IToolExecutionContext, StreamingToolAnalysisResult> analyze) : IToolStreamingAnalyzer
		{
			public StreamingToolAnalysisResult AnalyzeArgs(JsonNode? partialArgs, IToolExecutionContext ctx) =>
				analyze(partialArgs, ctx);
		}

		private sealed class SpecifierAdapter(
			Func<Specifier, JsonNode?, IToolExecutionContext, SpecifierMatchResult> analyze) : IToolSpecifierAnalyzer
		{
			public SpecifierMatchResult Analyze(Specifier specifier, JsonNode? args, IToolExecutionContext ctx) =>
				analyze(specifier, args, ctx);
		}

		private sealed class SyncAdapter(
			Func<JsonNode?, IToolExecutionContext, IReadOnlyList<ToolSyncKey>> analyze) : IToolSynchronizationAnalyzer
		{
			public IReadOnlyList<ToolSyncKey> AnalyzeSyncKeys(JsonNode? args, IToolExecutionContext ctx) =>
				analyze(args, ctx);
		}

		private sealed class ApprovalAdapter(
			Func<JsonNode?, IToolExecutionContext, CancellationToken, Task<ToolApprovalContext?>> initialize)
			: IToolApprovalInitializer
		{
			public Task<ToolApprovalContext?> InitializeApprovalAsync(
				IToolExecutionContext ctx, CancellationToken ct) =>
				initialize(ctx.Arguments.Effective, ctx, ct);
		}

		/// <summary>
		/// The parameter plan of one method: which slots it declares and how its JSON arguments are
		/// converted. Built once at descriptor-construction time.
		/// </summary>
		private sealed class Binder
		{
			private readonly object? _target;
			private readonly MethodInfo _method;
			private readonly ParameterInfo[] _parameters;
			private readonly ToolMethodCapability _capability;
			private readonly bool _requireArguments;

			private int _contextIndex = -1;
			private int _callIndex = -1;
			private int _originalArgsIndex = -1;
			private int _sharedContextIndex = -1;
			private int _cancellationTokenIndex = -1;
			private int _specifierIndex = -1;
			private int _capabilityIndex = -1;
			private readonly Dictionary<int, Type> _injections = [];
			private readonly Dictionary<JsonMemberAccessor, int> _arguments = [];

			public Binder(object? target, MethodInfo method, ToolMethodCapability capability,
				ToolArgumentsDescriptor? mainArguments)
			{
				ArgumentNullException.ThrowIfNull(method);
				if (target == null && !method.IsStatic)
					throw new ArgumentException("If the method target is null, the method must be static.", nameof(method));

				_target = target;
				_method = method;
				_capability = capability;
				_parameters = method.GetParameters();
				_requireArguments = capability != ToolMethodCapability.Streaming;
				ValidateReturnType(method.ReturnType);

				for (var index = 0; index < _parameters.Length; index++)
				{
					var parameter = _parameters[index];

					if (parameter.ParameterType == typeof(IToolExecutionContext))
					{
						RequireOnce(ref _contextIndex, index, $"{nameof(IToolExecutionContext)} can only be specified once.");
					}
					else if (parameter.ParameterType == typeof(IToolCall))
					{
						RequireOnce(ref _callIndex, index, $"{nameof(IToolCall)} can only be specified once.");
					}
					else if (parameter.ParameterType.IsAssignableTo(typeof(JsonNode)) &&
						parameter.IsDefined(typeof(OriginalArgsAttribute)))
					{
						RequireOnce(ref _originalArgsIndex, index, "[OriginalArgs] JsonNode can only be specified once.");
					}
					else if (parameter.IsDefined(typeof(SharedContextAttribute)))
					{
						RequireOnce(ref _sharedContextIndex, index, "[SharedContext] can only be specified once.");
					}
					else if (parameter.ParameterType == typeof(CancellationToken))
					{
						if (capability is ToolMethodCapability.Streaming or ToolMethodCapability.Specifier or ToolMethodCapability.Sync)
							throw new ArgumentException(
								$"A {capability} capability is synchronous and cannot take a CancellationToken.",
								nameof(method));
						RequireOnce(ref _cancellationTokenIndex, index,
							$"{nameof(CancellationToken)} can only be specified once.");
					}
					else if (parameter.ParameterType == typeof(Specifier))
					{
						if (capability != ToolMethodCapability.Specifier)
							throw new ArgumentException(
								$"{nameof(Specifier)} is only allowed in a specifier analyzer.", nameof(method));
						RequireOnce(ref _specifierIndex, index, $"{nameof(Specifier)} can only be specified once.");
					}
					else if (parameter.ParameterType == typeof(ToolMethodCapability))
					{
						// The capability is passed, not validated: a method that declares it can serve several
						// slots and branch on which one invoked it.
						RequireOnce(ref _capabilityIndex, index,
							$"{nameof(ToolMethodCapability)} can only be specified once.");
					}
					else if (parameter.IsDefined(typeof(InjectAttribute)))
					{
						_injections[index] = parameter.ParameterType;
					}
					else
					{
						var name = parameter.Name
							?? throw new ArgumentException("The method contains a parameter without a name.", nameof(method));
						// A capability's own default must survive: reusing the main argument's accessor would
						// make a required main argument required here too, and a recomputer must tolerate a
						// value a hook substitution left out.
						var accessor = mainArguments is not null &&
							mainArguments.TryGetClrName(name, out var shared) &&
							shared.ClrParameterAccessor is { } sharedAccessor &&
							!parameter.HasDefaultValue
								? sharedAccessor
								: new JsonMemberAccessor(parameter);

						if (!accessor.Include)
							continue;

						_arguments[accessor] = index;
					}
				}
			}

			/// <summary>
			/// Builds the argument descriptors of the main method, in declaration order.
			/// </summary>
			/// <param name="modifySchema">The tool's per-argument schema hook, or <see langword="null"/>.</param>
			public ToolArgumentsDescriptor DescribeArguments(Action<string, JsonObject>? modifySchema = null)
			{
				var arguments = ImmutableArray.CreateBuilder<ToolArgumentDescriptor>();
				string? mainName = null;

				// 'arguments' excludes the parameters the model does not see, so the order is the order of
				// the declared arguments, not of the method signature.
				foreach (var accessor in _arguments.Keys.OrderBy(accessor => _arguments[accessor]))
				{
					var argument = ToolArgumentDescriptor.FromClr(accessor, arguments.Count, modifySchema);
					arguments.Add(argument);

					if (!argument.IsMain)
						continue;

					if (mainName is not null)
						throw new ArgumentException(
							$"The tool method declares more than one [MainArgument] parameter ('{mainName}' and '{argument.Name}').",
							nameof(_method));

					mainName = argument.Name;
				}

				return new ToolArgumentsDescriptor
				{
					Arguments = arguments.ToImmutable(),
					MainName = mainName
				};
			}

			/// <summary>
			/// Binds the parameters of one invocation and invokes the method.
			/// </summary>
			/// <param name="args">The effective arguments.</param>
			/// <param name="ctx">The invocation context.</param>
			/// <param name="ct">The cancellation token, where the capability is asynchronous.</param>
			/// <param name="specifier">The specifier being analysed, for the specifier capability.</param>
			/// <returns>The raw return value of the method.</returns>
			public object? Invoke(JsonNode? args, IToolExecutionContext ctx, CancellationToken ct, Specifier? specifier)
			{
				var inParams = new object?[_parameters.Length];
				var argumentObject = args as JsonObject;

				// A tool whose arguments are not a JSON object takes one bare value: the whole node is that
				// value. The same tolerance covers a single-argument tool that was called with a bare value.
				var bareValue = args is not null && argumentObject is null && _arguments.Count == 1;

				try
				{
					for (var index = 0; index < _parameters.Length; index++)
						if (_parameters[index].HasDefaultValue)
							inParams[index] = _parameters[index].DefaultValue;

					foreach (var (index, serviceType) in _injections)
						inParams[index] = ctx.Services.GetService(serviceType);

					foreach (var (accessor, index) in _arguments)
					{
						if (argumentObject is not null && argumentObject.ContainsKey(accessor.Name))
						{
							inParams[index] = ToolArgsJsonNodeConverter.Convert(argumentObject[accessor.Name],
								_parameters[index].ParameterType, accessor.Name);
						}
						else if (bareValue)
						{
							inParams[index] = ToolArgsJsonNodeConverter.Convert(args,
								_parameters[index].ParameterType, accessor.Name);
						}
						else if (accessor.HasDefaultValue)
						{
							inParams[index] = accessor.DefaultValue;
						}
						else if (_requireArguments)
						{
							throw new ArgumentException($"Missing required parameter '{accessor.Name}'.");
						}
					}

					if (_contextIndex != -1)
						inParams[_contextIndex] = ctx;
					if (_callIndex != -1)
						inParams[_callIndex] = ctx.Call;
					if (_originalArgsIndex != -1)
						inParams[_originalArgsIndex] = args;
					if (_sharedContextIndex != -1)
						inParams[_sharedContextIndex] = ctx.SharedContext;
					if (_cancellationTokenIndex != -1)
						inParams[_cancellationTokenIndex] = ct;
					if (_specifierIndex != -1)
						inParams[_specifierIndex] = specifier;
					if (_capabilityIndex != -1)
						inParams[_capabilityIndex] = _capability;
				}
				catch (Exception ex)
				{
					throw new ArgumentException($"Failed to deserialize tool arguments: {ex.Message}", ex);
				}

				var value = _method.Invoke(_target, inParams);

				if (_sharedContextIndex != -1)
					ctx.SharedContext = inParams[_sharedContextIndex];

				return value;
			}

			private void RequireOnce(ref int slot, int index, string message)
			{
				if (slot != -1)
					throw new ArgumentException(message);
				slot = index;
			}

			private void ValidateReturnType(Type returnType)
			{
				// A delegate that serves several capabilities cannot declare their different result types:
				// 'object' is accepted everywhere and unwrapped by the capability's own mapping.
				if (returnType == typeof(object))
					return;

				var allowed = _capability switch
				{
					ToolMethodCapability.Main => returnType == typeof(ToolExecutionResult) ||
						returnType == typeof(Task<ToolExecutionResult>) ||
						returnType == typeof(Task<object>) ||
						returnType == typeof(ToolResult) ||
						returnType == typeof(Task<ToolResult>) ||
						returnType == typeof(string) ||
						returnType == typeof(Task<string>) ||
						returnType == typeof(void) ||
						returnType == typeof(Task),

					ToolMethodCapability.Preview => returnType == typeof(PreviewToolExecutionResult) ||
						returnType == typeof(Task<PreviewToolExecutionResult>) ||
						returnType == typeof(void) ||
						returnType == typeof(Task),

					ToolMethodCapability.Streaming => returnType == typeof(StreamingToolAnalysisResult) ||
						returnType == typeof(void),

					ToolMethodCapability.Specifier => returnType == typeof(SpecifierMatchResult) ||
						returnType == typeof(void),

					ToolMethodCapability.Sync => returnType == typeof(IReadOnlyList<ToolSyncKey>) ||
						returnType == typeof(IEnumerable<ToolSyncKey>) ||
						returnType == typeof(ToolSyncKey[]) ||
						returnType == typeof(ImmutableList<ToolSyncKey>) ||
						returnType == typeof(void),

					ToolMethodCapability.Approval => returnType == typeof(ToolApprovalContext) ||
						returnType == typeof(Task<ToolApprovalContext>),

					ToolMethodCapability.Recomputer => returnType == typeof(void) || returnType == typeof(Task) ||
						returnType == typeof(Task<object>),

					_ => false
				};

				if (!allowed)
					throw new ArgumentException(
						$"The return type '{returnType}' is not supported by the {_capability} capability.",
						_method.Name);
			}
		}
	}
}
