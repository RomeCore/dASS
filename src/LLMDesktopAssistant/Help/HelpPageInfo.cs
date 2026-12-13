using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Help
{
	/// <summary>
	/// One help page: a markdown document written in a single locale, with the place it takes in the help tree.
	/// </summary>
	/// <remarks>
	/// The page is an addon because the pages of an addon pack are collected like every other addon kind, while
	/// the help control itself only needs the collection it receives. <see cref="Name"/> is the page path
	/// ('chat/agents'), so the tree layout and the addon identity are the same thing; <see cref="Locale"/> lets
	/// translations of one page live in the same collection and <see cref="ImageBaseUri"/> is what the relative
	/// images of the document resolve against.
	/// </remarks>
	public class HelpPageInfo : AddonChangedBase<HelpPageInfo, HelpPageChange>
	{
		/// <summary>
		/// Gets or sets the locale the page is written in, or an empty string for the neutral document.
		/// Defaults to the locale suffix of the file name (a 'chat.ru-RU.md' page is Russian).
		/// </summary>
		public string Locale
		{
			get => field ??= Path is null ? string.Empty : HelpPagePath.GetLocale(Path);
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// Gets or sets the URI, with a trailing slash, that relative image links of the page resolve against.
		/// Defaults to the 'help' folder the file came from, so a pack page resolves its images from disk; a page
		/// that has no file of its own gets it from the source that produced the document, before the page is frozen.
		/// </summary>
		public string? ImageBaseUri
		{
			get
			{
				if (field is not null)
					return field;

				return Path is { } path && System.IO.Path.IsPathRooted(path)
					? HelpPagePath.GetImageBaseUri(path, SourcePack)
					: null;
			}
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// Gets the path of the page inside the help folder, for example 'chat/agents'.
		/// </summary>
		public string PagePath => Name;

		/// <summary>
		/// Gets the category breadcrumb of the page without its own name, for example 'chat' or 'tools'.
		/// </summary>
		public string Category => Name.Contains('/') ? Name[..Name.LastIndexOf('/')] : string.Empty;

		/// <summary>
		/// Gets the display name of the scope the page belongs to, or an empty string for the built-in pages.
		/// </summary>
		public string ScopeName => SourcePack?.Name ?? string.Empty;

		/// <summary>
		/// Gets the identity of the page scope: the path of the source pack, or an empty string for the built-in
		/// pages and for pages that come from a bare help folder.
		/// </summary>
		public string ScopeKey => SourcePack?.Path ?? string.Empty;

		/// <summary>
		/// Gets the key that keeps two packs' pages of the same path and two locales of the same page apart.
		/// </summary>
		public override string Key => $"{ScopeKey}|{Name}|{Locale}";

		/// <summary>
		/// Derives the catalogue summary from the document when neither the file nor its frontmatter declares one.
		/// </summary>
		/// <remarks>
		/// The addon catalogue ranks and shows the description, and a help page is written as prose under a heading, so
		/// the opening sentence is the summary. The parse fills the description before this runs and freezes the page
		/// right after it, so this is the last point where a missing one can still be supplied.
		/// </remarks>
		protected override void ValidatePropertiesCore(AppendOnlyList<string> errors)
		{
			base.ValidatePropertiesCore(errors);

			if (string.IsNullOrWhiteSpace(Description) && !string.IsNullOrWhiteSpace(Body))
				Description = HelpPageMarkdown.GetSummary(Body);
		}
	}
}
