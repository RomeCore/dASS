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
	/// <param name="Scaffolding">The rest: the wrapper, the instructions and whatever the estimator rounded.</param>
	/// <remarks>
	/// <see cref="Scaffolding"/> is a residual, so the four numbers reconcile by construction. What can still be
	/// wrong is its sign and the per-fragment estimates themselves, which is what the tests check.
	/// </remarks>
	public sealed record AddonFootprintSection(int Total, int Items, int Names, int Scaffolding)
	{
		/// <summary>
		/// Builds the accounting of a section from its rendered text and the renders of its addons.
		/// </summary>
		/// <param name="sectionText">The text the section renderer produced.</param>
		/// <param name="itemTexts">The render of every item of the section, each on its own.</param>
		/// <param name="nameTexts">The render of every announced name line, each on its own.</param>
		/// <returns>The accounting of the section.</returns>
		public static AddonFootprintSection Compute(string sectionText,
			IEnumerable<string> itemTexts, IEnumerable<string> nameTexts)
		{
			var total = HeuristicTokenizer.Estimate(sectionText);
			var items = itemTexts.Sum(text => HeuristicTokenizer.Estimate(text));
			var names = nameTexts.Sum(text => HeuristicTokenizer.Estimate(text));

			return new AddonFootprintSection(total, items, names, total - items - names);
		}
	}
}
