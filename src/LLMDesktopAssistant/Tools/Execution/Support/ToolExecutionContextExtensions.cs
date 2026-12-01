using LLMDesktopAssistant.Tools.Execution.Domain;

namespace LLMDesktopAssistant.Tools.Execution.Support
{
	public static class ToolExecutionContextExtensions
	{
		extension(IToolExecutionContext context)
		{
			/// <summary>
			/// The behaviour the descriptor declares, which a recomputer narrows or widens instead of
			/// building a set from <see cref="ToolBehaviour.None"/>.
			/// </summary>
			public ToolBehaviour DeclaredBehaviour => context.Descriptor.DefaultExpectedBehaviour;
		}
	}
}
