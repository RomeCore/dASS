using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Tools.Execution.Domain;

namespace LLMDesktopAssistant.Tools.Execution.Services
{
	[Service(typeof(IToolInitializationService))]
	public class ToolInitializationService : IToolInitializationService
	{
		/// <summary>
		/// Initializes the tool execution context.
		/// </summary>
		/// <param name="ctx">The invocation context.</param>
		public void Initialize(IToolExecutionContext ctx, ref CancellationToken ct)
		{
			var call = ctx.Call;

			// The context belongs to the invocation, not to one stage: the card reads it from the moment the
			// call appears and settlement drops it. Runtime-only, never persisted.
			call.ExecutionContext = ctx;

			call.ExpectedBehaviour = null;
			call.ResultContent = null;
			call.Status = ToolStatus.None;
			call.StatusIcon = ctx.Descriptor.Icon;
			call.StatusTitle = null;
			call.StructuredResult = null;
			call.UseMarkdown = false;
			call.ClearAttachments();

			// A restart reuses the call, so the progress of the previous run must not survive it.
			call.SetProgress(null, 0, 1);

			call.CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
			ct = call.CancellationTokenSource.Token;
		}
	}
}
