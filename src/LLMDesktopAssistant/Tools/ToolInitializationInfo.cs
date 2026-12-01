using System.Text.Json.Nodes;

namespace LLMDesktopAssistant.Tools
{
	/// <summary>
	/// The initialization information for a <see cref="ToolInfo"/>. Every executor slot is a plain
	/// delegate; <see cref="ToolInfo.Create"/> binds each of them through the
	/// <see cref="Execution.Executors.ToolMethodBinder"/>.
	/// </summary>
	/// <remarks>
	/// The slots are delegates rather than already-built executors so a tool module declares its
	/// capabilities as ordinary methods, with the same argument binding and schema generation as its
	/// main method.
	/// </remarks>
	public class ToolInitializationInfo : ToolInfo
	{
		/// <summary>
		/// The main executor delegate. Required.
		/// </summary>
		public required Delegate Executor { get; init; }

		/// <summary>
		/// The streaming analyzer delegate, invoked on every update of the tool call arguments.
		/// </summary>
		public Delegate? StreamingAnalyzer { get; init; }

		/// <summary>
		/// The preview executor delegate, invoked before the main executor and the specifier analyzer.
		/// </summary>
		/// <remarks>
		/// Deprecated: a preview decides before the confirmation stage, and the confirmation can change
		/// the arguments afterwards, so its verdict is stale by the time the tool runs. A preview can also
		/// short-circuit the policy stage and report a failure the policy would have refused. Write the
		/// prediction into the recomputer and report errors from the main executor.
		/// </remarks>
		public Delegate? PreviewExecutor { get; init; }

		/// <summary>
		/// The specifier analyzer delegate, used to check the tool call arguments against a specifier.
		/// </summary>
		public Delegate? SpecifierAnalyzer { get; init; }

		/// <summary>
		/// The synchronization analyzer delegate, used to derive per-invocation synchronization keys
		/// from the arguments.
		/// </summary>
		public new Delegate? SyncAnalyzer { get; init; }

		/// <summary>
		/// The tool's own approval interface delegate, or <see langword="null"/> when the generic consent
		/// panel handles the decision. The delegate returns <see cref="Execution.Domain.ToolApprovalResult"/>.
		/// </summary>
		public new Delegate? Approval { get; init; }

		/// <summary>
		/// The argument recomputation delegate, or <see langword="null"/> when the tool has nothing to
		/// rebuild. It returns <see cref="Task"/> or nothing.
		/// </summary>
		public new Delegate? Recomputer { get; init; }

		/// <summary>
		/// The hook that adjusts the schema of one argument after it was generated, for the cases
		/// reflection cannot know: an <c>enum</c> narrowed to the values this machine supports, a
		/// description filled from the real list. It receives the JSON name of the argument - the same
		/// name a specifier rule writes - and that argument's original schema, so it can never reshape
		/// the argument set or another argument.
		/// </summary>
		public Action<string, JsonObject>? ModifyArgumentSchema { get; init; }
	}
}
