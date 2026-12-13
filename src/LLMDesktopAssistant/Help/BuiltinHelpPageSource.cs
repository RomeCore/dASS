using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.Parsers;
using LLMDesktopAssistant.Addons.Sources;
using LLMDesktopAssistant.Services;

namespace LLMDesktopAssistant.Help
{
	/// <summary>
	/// Feeds the embedded help documentation into the help page collection as ordinary pages.
	/// </summary>
	/// <remarks>
	/// The built-in pages take no space in a pack, so they have no files to be loaded from: they are parsed from
	/// their embedded text by the same parser the packs use, with a document path that stands for the file, and
	/// they are contributed as an additional addon source - exactly the seam the page collection already merges
	/// with the file sources. Only the image base is the source's own, so the parsed page is cloned before it is
	/// frozen: the clone is still mutable, and the parse cannot know that the document it just read came from a
	/// resource rather than from disk.
	/// </remarks>
	[Service(typeof(IAdditionalAddonSource<HelpPageInfo>))]
	public class BuiltinHelpPageSource(HelpDocumentStore store, IAddonFileParser<HelpPageInfo> parser)
		: StaticAddonSource<HelpPageInfo>(CreatePages(store, parser))
	{
		/// <summary>
		/// The conflict order of a built-in page. Pages that share a key with one - the ones a user put into a bare
		/// help folder, which carries no pack identity - lose to the documentation the application ships.
		/// </summary>
		public const int OverrideOrder = 1000;

		private static IEnumerable<HelpPageInfo> CreatePages(HelpDocumentStore store, IAddonFileParser<HelpPageInfo> parser)
		{
			foreach (var document in store.GetDocuments())
			{
				var documentInfo = new AddonPathInfo(HelpPagePath.GetDocumentPath(document.Path, document.Locale), true);

				foreach (var parsed in parser.Parse(document.Content, documentInfo))
				{
					var page = parsed.Clone();
					page.ImageBaseUri = store.ImageBaseUri;
					page.OverrideOrder = OverrideOrder;
					page.Freeze();

					yield return page;
				}
			}
		}
	}
}
