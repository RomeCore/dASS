using LLMDesktopAssistant.Utils.Language;

namespace LLMDesktopAssistant.Prompting.Footprints
{
	/// <summary>
	/// The token accounting of one prompt section: its total, what its items and names account for, and the
	/// scaffolding that belongs to no single addon.
	/// </summary>
	/// <param name="Total">The estimate of the rendered section text.</param>
	/// <param name="Items">The sum of the estimates of the item renders.</param>
	/// <param name="Names">The sum of the estimates of the announced name lines.</param>
	/// <param name="Scaffolding">The rest of the text: the wrapper, the instructions and whatever the estimator rounded.</param>
	/// <remarks>
	/// The four numbers reconcile by construction, because <see cref="Scaffolding"/> is a residual. A tool section is the
	/// one kind whose total exceeds its own text - the definitions travel in the `tools` array - and its definitions
	/// are simply its items, so the identity still holds.
	/// </remarks>
	public sealed record PromptSectionFootprint(int Total, int Items, int Names, int Scaffolding)
	{
		/// <summary>
		/// Builds the accounting of a section from its rendered text and the renders of its addons.
		/// </summary>
		/// <param name="sectionText">The text the section renderer produced.</param>
		/// <param name="itemTexts">The render of every item of the section, each on its own.</param>
		/// <param name="nameTexts">The render of every announced name line, each on its own.</param>
		/// <returns>The accounting of the section.</returns>
		public static PromptSectionFootprint Compute(string sectionText,
			IEnumerable<string> itemTexts, IEnumerable<string> nameTexts)
		{
			var total = HeuristicTokenizer.Estimate(sectionText);
			var items = itemTexts.Sum(text => HeuristicTokenizer.Estimate(text));
			var names = nameTexts.Sum(text => HeuristicTokenizer.Estimate(text));

			return new PromptSectionFootprint(total, items, names, total - items - names);
		}

		/// <summary>
		/// Builds the accounting of a section that has no per-addon breakdown: all of its text is scaffolding.
		/// </summary>
		/// <param name="sectionText">The text the section renderer produced.</param>
		/// <returns>The accounting of the section.</returns>
		public static PromptSectionFootprint OfText(string sectionText)
		{
			var total = HeuristicTokenizer.Estimate(sectionText);
			return new PromptSectionFootprint(total, 0, 0, total);
		}
	}
}
