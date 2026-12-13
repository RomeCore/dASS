using System.Globalization;
using LLMDesktopAssistant.Utils.Language;

namespace LLMDesktopAssistant.LLM.MVVM.PromptAudit
{
	/// <summary>
	/// One piece of per-turn prompt-state text: its name, the text itself and what it costs.
	/// </summary>
	/// <param name="name">The name the block is listed under: an anchor id, a stamp discriminator, a section kind.</param>
	/// <param name="text">The stored text the model received.</param>
	/// <remarks>
	/// The number is an estimate of the same text the block shows, spelled the way every other audit surface spells it.
	/// </remarks>
	public sealed class PromptTextBlockViewModel(string name, string text)
	{
		/// <summary>
		/// Gets the name the block is listed under.
		/// </summary>
		public string Name { get; } = name;

		/// <summary>
		/// Gets the stored text the model received.
		/// </summary>
		public string Text { get; } = text;

		/// <summary>
		/// Gets the estimate of the text, marked as an estimate.
		/// </summary>
		public string TokensText =>
			$"≈{HeuristicTokenizer.Estimate(Text).ToString("N0", CultureInfo.CurrentCulture)}";
	}
}
