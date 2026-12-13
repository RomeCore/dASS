using LLMDesktopAssistant.Prompting.Footprints;

namespace LLMDesktopAssistant.Prompting.Context
{
	/// <summary>
	/// The per-kind implementation of <see cref="IPromptSectionAccountant"/>: how one section splits its own text
	/// between its items, its announced names and its wrapper.
	/// </summary>
	/// <typeparam name="TState">The state the section captures.</typeparam>
	public interface IPromptSectionFootprintProvider<TState>
		where TState : PromptSectionStateBase
	{
		/// <summary>
		/// Estimates the accounting of one captured state.
		/// </summary>
		/// <param name="state">The state to price.</param>
		/// <returns>The accounting of the section.</returns>
		PromptSectionFootprint Account(TState state);
	}
}
