using System.Collections.Specialized;
using System.ComponentModel;
using System.Text.RegularExpressions;
using LLMDesktopAssistant.Controls.Links;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Settings.Application;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Help
{
	/// <summary>
	/// View model of the reusable help pages control: folds a reactive page collection into a tree and renders the
	/// selected page as markdown.
	/// </summary>
	/// <remarks>
	/// The collection is the only input, so the same control serves the application viewer and the chat one.
	/// The tree is maintained from the collection notifications themselves: an added page takes its place, a removed
	/// page releases its node, and every other node keeps its identity, so the viewer keeps its selection and its
	/// expanded branches while pages come and go.
	/// </remarks>
	[ViewModelFor(typeof(HelpView))]
	public partial class HelpViewModel : ViewModelBase
	{
		private readonly List<HelpPageInfo> _subscribed = [];
		private string _locale;
		private string? _selectedKey;

		/// <summary>
		/// Gets the reactive collection of pages the control shows: the chat set of the help page collector.
		/// </summary>
		public ReadOnlyObservableCollection<HelpPageInfo> Pages { get; }

		/// <summary>
		/// Gets the first-level nodes of the help tree. The collection itself never changes: nodes come and go inside it.
		/// </summary>
		public RangeObservableCollection<HelpPageNode> RootNodes { get; } = [];

		/// <summary>
		/// Gets or sets the selected node. Selecting a page updates <see cref="MarkdownText"/>.
		/// </summary>
		public HelpPageNode? SelectedNode
		{
			get;
			set
			{
				if (!SetProperty(ref field, value))
					return;

				_selectedKey = value?.Key;
				UpdateMarkdown();
			}
		}

		/// <summary>
		/// Gets the markdown of the selected page, or a placeholder when a category is selected.
		/// </summary>
		public string MarkdownText
		{
			get => field ?? string.Empty;
			private set => SetProperty(ref field, value);
		}

		/// <summary>
		/// Gets the callback that handles link clicks: <see langword="true"/> when the link navigated to another
		/// page, <see langword="false"/> when the link belongs to the shell.
		/// </summary>
		public Func<Uri, bool> LinkClicked { get; }

		/// <summary>
		/// Gets the provider of hover previews for links that point at another help page: the page title and its
		/// description.
		/// </summary>
		public ILinkPreviewContentProvider LinkPreviewContentProvider { get; }

		/// <summary>
		/// Initializes a new instance of the <see cref="HelpViewModel"/> class.
		/// </summary>
		/// <param name="pages">The reactive collection of pages the control shows.</param>
		public HelpViewModel(ReadOnlyObservableCollection<HelpPageInfo> pages)
		{
			ArgumentNullException.ThrowIfNull(pages);

			Pages = pages;
			_locale = GetCurrentLocale();
			LinkClicked = HandleLinkClicked;
			LinkPreviewContentProvider = new PageLinkPreviewProvider(this);

			foreach (var page in pages)
				ApplyAdded(page);

			UpdateMarkdown();

			if (Pages.CanRaiseCollectionChanged)
				Pages.CollectionChanged += OnPagesChanged;

			LocalizationManager.StaticLanguageChanged += OnLanguageChanged;
		}

		/// <summary>
		/// Applies the notification itself: the collection never reports a reset, so every change names the items it
		/// added and removed and only those items are folded into the tree.
		/// </summary>
		private void OnPagesChanged(object? sender, NotifyCollectionChangedEventArgs e)
		{
			switch (e.Action)
			{
				case NotifyCollectionChangedAction.Add:
				case NotifyCollectionChangedAction.Move:
					foreach (var page in e.NewItems?.OfType<HelpPageInfo>() ?? [])
						ApplyAdded(page);
					break;

				case NotifyCollectionChangedAction.Remove:
					foreach (var page in e.OldItems?.OfType<HelpPageInfo>() ?? [])
						ApplyRemoved(page);
					break;

				case NotifyCollectionChangedAction.Replace:
					foreach (var page in e.OldItems?.OfType<HelpPageInfo>() ?? [])
						ApplyRemoved(page);
					foreach (var page in e.NewItems?.OfType<HelpPageInfo>() ?? [])
						ApplyAdded(page);
					break;
			}
		}

		/// <summary>
		/// Gives an added page its node, unless a better locale variant of the same path already holds it.
		/// </summary>
		private void ApplyAdded(HelpPageInfo page)
		{
			Subscribe(page);

			var node = FindNode(RootNodes, $"{page.ScopeKey}|{page.PagePath}");
			if (node?.Page is { } current && LocaleRank(page) > LocaleRank(current))
				return;

			var container = GetScopeContainer(page);
			node = EnsureNode(container, page.ScopeKey, page.PagePath, page.Order);

			if (!ReferenceEquals(node.Page, page))
				node.SetPage(page);

			SetNodeTitle(node);

			if (node.Key == _selectedKey)
				UpdateMarkdown();
		}

		/// <summary>
		/// Releases the node of a removed page: the next best locale variant takes the page over, and a page without
		/// variants leaves an empty node that is pruned together with the categories it leaves empty.
		/// </summary>
		private void ApplyRemoved(HelpPageInfo page)
		{
			Unsubscribe(page);

			var node = FindNode(RootNodes, $"{page.ScopeKey}|{page.PagePath}");
			if (node is null || !ReferenceEquals(node.Page, page))
				return;

			if (FindBestVariant(page.ScopeKey, page.PagePath) is { } replacement)
			{
				node.SetPage(replacement);
				SetNodeTitle(node);

				if (node.Key == _selectedKey)
					UpdateMarkdown();

				return;
			}

			node.SetPage(null);
			RemoveIfEmpty(RootNodes, node);

			if (node.Key == _selectedKey)
				UpdateMarkdown();
		}

		private HelpPageInfo? FindBestVariant(string scopeKey, string pagePath)
		{
			HelpPageInfo? best = null;

			foreach (var page in Pages)
			{
				if (!string.Equals(page.ScopeKey, scopeKey, StringComparison.Ordinal)
					|| !string.Equals(page.PagePath, pagePath, StringComparison.Ordinal))
					continue;

				if (best is null || LocaleRank(page) < LocaleRank(best))
					best = page;
			}

			return best;
		}

		/// <summary>
		/// The preference order of the locale variants of one page: the current locale, then the neutral document,
		/// then whatever the source has.
		/// </summary>
		private int LocaleRank(HelpPageInfo page)
		{
			if (LocaleEquals(page.Locale, _locale))
				return 0;

			return page.Locale.Length == 0 ? 1 : 2;
		}

		private RangeObservableCollection<HelpPageNode> GetScopeContainer(HelpPageInfo page)
		{
			if (page.ScopeKey.Length == 0)
				return RootNodes;

			var existing = RootNodes.FirstOrDefault(node => node.NodePath.Length == 0
				&& string.Equals(node.ScopeKey, page.ScopeKey, StringComparison.Ordinal));
			if (existing is not null)
				return existing.Children;

			var scopeNode = new HelpPageNode(page.ScopeKey, string.Empty);
			scopeNode.SetTitle(GetScopeTitle(page));
			RootNodes.Add(scopeNode);

			return scopeNode.Children;
		}

		/// <summary>
		/// Walks the category chain of a page, creating the missing nodes in their sorted place.
		/// </summary>
		private static HelpPageNode EnsureNode(RangeObservableCollection<HelpPageNode> container,
			string scopeKey, string pagePath, int order)
		{
			var segments = pagePath.Split('/');
			var current = container;
			HelpPageNode? node = null;
			var path = string.Empty;

			for (var i = 0; i < segments.Length; i++)
			{
				path = path.Length == 0 ? segments[i] : $"{path}/{segments[i]}";

				node = current.FirstOrDefault(candidate => string.Equals(candidate.NodePath, path, StringComparison.Ordinal));
				if (node is null)
				{
					node = new HelpPageNode(scopeKey, path);
					node.SetTitle(Locale.GetConstKey(Capitalize(segments[i])));
					current.Insert(GetInsertIndex(current, order, path), node);
				}

				current = node.Children;
			}

			return node!;
		}

		/// <summary>
		/// Finds the position that keeps the nodes ordered by <see cref="HelpPageInfo.Order"/> and then by path.
		/// </summary>
		private static int GetInsertIndex(RangeObservableCollection<HelpPageNode> container, int order, string path)
		{
			for (var i = 0; i < container.Count; i++)
			{
				var candidate = container[i];
				var candidateOrder = candidate.Page?.Order ?? 0;

				if (candidateOrder > order
					|| (candidateOrder == order && string.CompareOrdinal(candidate.NodePath, path) > 0))
					return i;
			}

			return container.Count;
		}

		/// <summary>
		/// Removes the node when it has nothing left to show, and prunes the categories it leaves empty, so a removed
		/// pack does not stay behind as an empty branch.
		/// </summary>
		private static bool RemoveIfEmpty(RangeObservableCollection<HelpPageNode> nodes, HelpPageNode node)
		{
			for (var i = 0; i < nodes.Count; i++)
			{
				var candidate = nodes[i];

				if (ReferenceEquals(candidate, node))
				{
					if (candidate.Page is not null || candidate.Children.Count > 0)
						return false;

					nodes.RemoveAt(i);
					return true;
				}

				if (!RemoveIfEmpty(candidate.Children, node))
					continue;

				// The child is gone, so this node may have become empty too.
				if (candidate.Page is null && candidate.Children.Count == 0)
				{
					nodes.RemoveAt(i);
					return true;
				}

				return false;
			}

			return false;
		}

		private static void SetNodeTitle(HelpPageNode node)
		{
			// A scope node is titled after its pack, which only the scope itself knows.
			if (node.NodePath.Length == 0)
				return;

			node.SetTitle(node.Page is { } page
				? GetPageTitle(page)
				: Locale.GetConstKey(Capitalize(node.NodePath.Split('/')[^1])));
		}

		/// <summary>
		/// Gets the title the tree shows. The addon's own display name wins; a page that declares none is titled by
		/// its first heading, because the heading is what the author wrote the page as.
		/// </summary>
		private static LocaleKeyBase GetPageTitle(HelpPageInfo page)
		{
			var declared = page.NameKey;
			if (!string.Equals(declared.Value, page.Name, StringComparison.Ordinal))
				return declared;

			if (TryGetHeading(page.Body, out var heading))
				return Locale.GetConstKey(heading);

			return Locale.GetConstKey(Capitalize(page.Name.Split('/')[^1]));
		}

		private static LocaleKeyBase GetScopeTitle(HelpPageInfo page)
		{
			var name = page.ScopeName.Length > 0
				? page.ScopeName
				: page.ScopeKey.Replace('\\', '/').Split('/')[^1];

			return Locale.GetConstKey(Capitalize(name));
		}

		private static string Capitalize(string name)
			=> name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name[1..];

		private void Subscribe(HelpPageInfo page)
		{
			if (_subscribed.Contains(page))
				return;

			page.PropertyChanged += OnPagePropertyChanged;
			_subscribed.Add(page);
		}

		private void Unsubscribe(HelpPageInfo page)
		{
			if (!_subscribed.Remove(page))
				return;

			page.PropertyChanged -= OnPagePropertyChanged;
		}

		private void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (sender is not HelpPageInfo page)
				return;

			var node = FindNode(RootNodes, $"{page.ScopeKey}|{page.PagePath}");
			if (node is null || !ReferenceEquals(node.Page, page))
				return;

			SetNodeTitle(node);

			if (node.Key == _selectedKey)
				UpdateMarkdown();
		}

		private void OnLanguageChanged(object? sender, string language)
		{
			_locale = GetCurrentLocale();

			// The language decides which variant of every page is shown, so the whole collection is folded again.
			foreach (var page in Pages)
				ApplyAdded(page);

			if (_selectedKey is not null)
				SelectedNode = FindNode(RootNodes, _selectedKey);

			UpdateMarkdown();
		}

		private void UpdateMarkdown()
		{
			MarkdownText = SelectedNode?.Page is { } page
				? ReplaceImageLinks(page.Body, page)
				: Locale.Get("help.select_document");
		}

		private bool HandleLinkClicked(Uri uri)
		{
			if (ResolveLinkNode(uri) is not { HasPage: true } node)
				return false;

			SelectedNode = node;
			return true;
		}

		/// <summary>
		/// Resolves a link of the selected page to the node it points at: links are resolved against the folder of
		/// the current page and stay inside the same scope.
		/// </summary>
		private HelpPageNode? ResolveLinkNode(Uri uri)
		{
			if (uri.IsAbsoluteUri)
				return null;

			var relativePath = uri.OriginalString;
			var fragmentIndex = relativePath.IndexOf('#');
			if (fragmentIndex >= 0)
				relativePath = relativePath[..fragmentIndex];

			if (relativePath.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
				relativePath = relativePath[..^3];

			var page = SelectedNode?.Page;
			var folder = page?.Category ?? string.Empty;
			var resolvedPath = ResolveRelativePath(folder, relativePath.Trim('/'));
			var scopeKey = SelectedNode?.ScopeKey ?? string.Empty;

			return FindNode(RootNodes, $"{scopeKey}|{resolvedPath}");
		}

		/// <summary>
		/// Rewrites the relative image links of a page against the base URI the page came with, so the markdown
		/// renderer never has to know whether the document is embedded or lives on disk.
		/// </summary>
		private static string ReplaceImageLinks(string markdown, HelpPageInfo page)
		{
			if (string.IsNullOrEmpty(page.ImageBaseUri))
				return markdown;

			var folder = page.Category;

			return ImageLinkRegex().Replace(markdown, match =>
			{
				var resolvedPath = ResolveRelativePath(folder, match.Groups[2].Value);
				return $"{match.Groups[1].Value}{page.ImageBaseUri}{resolvedPath}";
			});
		}

		private static string ResolveRelativePath(string folder, string relativePath)
		{
			var combined = folder.Length == 0 ? relativePath : $"{folder}/{relativePath}";

			var segments = new List<string>();
			foreach (var segment in combined.Split('/'))
			{
				if (segment.Length == 0 || segment == ".")
					continue;
				if (segment == "..")
				{
					if (segments.Count > 0)
						segments.RemoveAt(segments.Count - 1);
					continue;
				}
				segments.Add(segment);
			}

			return string.Join('/', segments);
		}

		private static HelpPageNode? FindNode(IEnumerable<HelpPageNode> nodes, string key)
		{
			foreach (var node in nodes)
			{
				if (string.Equals(node.Key, key, StringComparison.Ordinal))
					return node;
				if (FindNode(node.Children, key) is { } found)
					return found;
			}

			return null;
		}

		private static bool LocaleEquals(string left, string right)
			=> string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

		private static bool TryGetHeading(string content, out string heading)
		{
			var match = HeadingRegex().Match(content);
			heading = match.Success ? match.Groups[1].Value.Trim() : string.Empty;
			return match.Success;
		}

		private static string GetCurrentLocale()
			=> ApplicationStartupSettingsAccessor.Current.Language ?? string.Empty;

		/// <summary>
		/// Turns a link to another help page into hover preview content.
		/// </summary>
		private sealed class PageLinkPreviewProvider(HelpViewModel owner) : ILinkPreviewContentProvider
		{
			/// <inheritdoc/>
			public LinkPreviewContent? GetPreview(Uri href)
			{
				if (owner.ResolveLinkNode(href)?.Page is not { } page)
					return null;

				return new LinkPreviewContent(
					page.PagePath,
					GetPageTitle(page).Value,
					string.IsNullOrWhiteSpace(page.Description) ? null : page.Description);
			}
		}

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (!disposing)
				return;

			if (Pages.CanRaiseCollectionChanged)
				Pages.CollectionChanged -= OnPagesChanged;

			LocalizationManager.StaticLanguageChanged -= OnLanguageChanged;

			foreach (var page in _subscribed)
				page.PropertyChanged -= OnPagePropertyChanged;
			_subscribed.Clear();
		}

		[GeneratedRegex(@"^\s*#\s+(.+?)\s*$", RegexOptions.Multiline)]
		private static partial Regex HeadingRegex();

		[GeneratedRegex(@"(!\[[^\]]*\]\()(?!\w+://)([^)\s]+\.(?:png|jpe?g|gif|svg|webp))", RegexOptions.IgnoreCase)]
		private static partial Regex ImageLinkRegex();
	}
}
