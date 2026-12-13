using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.Loading;
using LLMDesktopAssistant.Services;

namespace LLMDesktopAssistant.Help
{
	/// <summary>
	/// The locator that finds help pages: every markdown file under a pack's <c>help/</c> folder, at any depth.
	/// </summary>
	/// <remarks>
	/// This kind does not use <see cref="AddonFileLocatorBase{T}"/> on purpose: the folder tree is the page tree, so
	/// the scan has to recurse, and it must not deduplicate two files that differ only by their locale suffix
	/// ('chat.md' and 'chat.ru-RU.md' are one page in two languages, not two forms of one addon). The
	/// <c>assets/</c> folders are skipped - images are referenced by the pages, not pages themselves.
	/// </remarks>
	[Service(typeof(IAddonFileLocator<HelpPageInfo>))]
	public class HelpPageFileLocator : IAddonFileLocator<HelpPageInfo>
	{
		/// <inheritdoc/>
		public string[] Folders => [HelpPagePath.FolderName];

		/// <inheritdoc/>
		public string[] Extensions => [".md"];

		/// <inheritdoc/>
		public bool AllowShortFormat => true;

		/// <inheritdoc/>
		public string? FullFormatName => null;

		/// <inheritdoc/>
		public IEnumerable<AddonPathInfo> LocateFiles(AddonFileLocatorConfiguration config)
		{
			foreach (var pack in config.PackPaths ?? [])
			{
				if (!Directory.Exists(pack.Path))
				{
					yield return pack;
					continue;
				}

				var helpFolder = Path.Combine(pack.Path, HelpPagePath.FolderName);
				if (!Directory.Exists(helpFolder))
					continue;

				foreach (var file in EnumeratePages(helpFolder))
					yield return new AddonPathInfo(file, true, pack.SourcePack);
			}

			foreach (var folder in config.FolderPaths ?? [])
			{
				if (!Directory.Exists(folder.Path))
				{
					yield return folder;
					continue;
				}

				foreach (var file in EnumeratePages(folder.Path))
					yield return new AddonPathInfo(file, true, folder.SourcePack);
			}

			foreach (var file in config.AddonFiles ?? [])
				yield return file;
		}

		private static IEnumerable<string> EnumeratePages(string folder)
		{
			foreach (var file in Directory.EnumerateFiles(folder, "*.md", SearchOption.AllDirectories)
				.Order(StringComparer.Ordinal))
			{
				if (!IsUnderAssets(folder, file))
					yield return file;
			}
		}

		private static bool IsUnderAssets(string root, string file)
		{
			var relative = Path.GetRelativePath(root, file);

			foreach (var segment in relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]))
				if (string.Equals(segment, "assets", StringComparison.OrdinalIgnoreCase))
					return true;

			return false;
		}
	}
}
