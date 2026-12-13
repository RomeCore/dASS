using System.Text.RegularExpressions;
using LLMDesktopAssistant.Addons;

namespace LLMDesktopAssistant.Help
{
	/// <summary>
	/// Resolves the identity of a help page from the place of its document: the page path inside the help folder
	/// and the locale its name suffix declares.
	/// </summary>
	/// <remarks>
	/// The folder tree is the help tree, so nothing about the page has to be declared in the document itself:
	/// 'pack/help/chat/agents.md' is the page 'chat/agents', and 'pack/help/chat/agents.ru-RU.md' is its Russian
	/// variant. Pages are looked up from the 'help' folder of a pack, or from the nearest 'help' folder above the
	/// file when the source is a bare directory. A document that has no file at all - an embedded one - is parsed
	/// from a path relative to its help folder (see <see cref="GetDocumentPath"/>), which the same rules resolve.
	/// </remarks>
	internal static partial class HelpPagePath
	{
		/// <summary>
		/// The folder an addon pack keeps its help pages in.
		/// </summary>
		public const string FolderName = "help";

		/// <summary>
		/// Gets the folder the page paths and the page images are relative to, or <see langword="null"/> when the
		/// file is not inside a help folder at all.
		/// </summary>
		public static string? GetHelpRoot(string filePath, AddonPackInfo? pack)
		{
			if (pack is not null)
			{
				var packHelp = Path.Combine(pack.Path, FolderName);
				if (Directory.Exists(packHelp))
					return packHelp;
			}

			var directory = Path.GetDirectoryName(filePath);
			while (!string.IsNullOrEmpty(directory))
			{
				if (string.Equals(Path.GetFileName(directory), FolderName, StringComparison.OrdinalIgnoreCase))
					return directory;

				directory = Path.GetDirectoryName(directory);
			}

			return null;
		}

		/// <summary>
		/// Gets the page path of the document: its location relative to the help folder without the extension and
		/// without the locale suffix, using forward slashes.
		/// </summary>
		public static string GetPageName(string filePath, AddonPackInfo? pack)
		{
			var isFile = Path.IsPathRooted(filePath);
			var root = isFile ? GetHelpRoot(filePath, pack) : null;

			var name = root is not null
				? Path.GetRelativePath(root, filePath)
				: isFile ? Path.GetFileName(filePath) : filePath;

			name = name.Replace('\\', '/');

			if (name.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
				name = name[..^3];

			var match = LocaleSuffixRegex().Match(name);
			return match.Success ? match.Groups[1].Value : name;
		}

		/// <summary>
		/// Gets the locale the document name declares, or an empty string for the neutral document.
		/// </summary>
		public static string GetLocale(string filePath)
		{
			var match = LocaleSuffixRegex().Match(Path.GetFileNameWithoutExtension(filePath.Replace('\\', '/')));
			return match.Success ? match.Groups[2].Value : string.Empty;
		}

		/// <summary>
		/// Gets the base URI, with a trailing slash, that relative images of the page resolve against, or
		/// <see langword="null"/> for a document that has no file of its own.
		/// </summary>
		public static string? GetImageBaseUri(string filePath, AddonPackInfo? pack)
		{
			if (!Path.IsPathRooted(filePath))
				return null;

			var root = GetHelpRoot(filePath, pack) ?? Path.GetDirectoryName(filePath);
			if (string.IsNullOrEmpty(root))
				return null;

			return new Uri(Path.GetFullPath(root) + Path.DirectorySeparatorChar).AbsoluteUri;
		}

		/// <summary>
		/// Gets the path a document that has no file is parsed with: its page path plus the extension and the locale
		/// suffix a real file would carry.
		/// </summary>
		public static string GetDocumentPath(string pagePath, string locale)
			=> locale.Length == 0 ? $"{pagePath}.md" : $"{pagePath}.{locale}.md";

		[GeneratedRegex(@"^(.+)\.([a-z]{2}(?:-[A-Z]{2})?)$")]
		private static partial Regex LocaleSuffixRegex();
	}
}
