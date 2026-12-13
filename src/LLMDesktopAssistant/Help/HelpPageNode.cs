using LLMDesktopAssistant.Controls.Icons;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Help
{
	/// <summary>
	/// A node of the help tree: a category that groups pages, a page, or a category that has a page of its own.
	/// </summary>
	/// <remarks>
	/// Nodes are stable: a page reload swaps the page the node carries instead of replacing the node, so the
	/// viewer keeps its selection and its expanded branches. The title is a <see cref="LocaleKeyBase"/> because the
	/// visible language of a page is decided by the page itself: a new variant means a new title, resolved by the
	/// same localization pipeline as the rest of the UI.
	/// </remarks>
	public class HelpPageNode : NotifyPropertyChanged
	{
		/// <summary>
		/// Gets the path of the node inside its scope, for example 'chat' or 'chat/agents'.
		/// An empty path marks the root node of a scope (an addon pack).
		/// </summary>
		public string NodePath { get; }

		/// <summary>
		/// Gets the identity of the scope the node belongs to; an empty string for the built-in pages.
		/// </summary>
		public string ScopeKey { get; }

		/// <summary>
		/// Gets the key that identifies the node in the whole tree.
		/// </summary>
		public string Key => $"{ScopeKey}|{NodePath}";

		/// <summary>
		/// Gets the page the node carries, or <see langword="null"/> for a pure category.
		/// </summary>
		public HelpPageInfo? Page { get; private set; }

		/// <summary>
		/// Gets a value indicating whether the node has a page of its own.
		/// </summary>
		public bool HasPage => Page is not null;

		/// <summary>
		/// Gets the icon the tree draws: the page's own icon, or <see cref="VisualIconKind.None"/> for a node whose
		/// page declares none.
		/// </summary>
		public VisualIconKind Icon => Page?.Icon ?? VisualIconKind.None;

		/// <summary>
		/// Gets a value indicating whether the node has an icon of its own.
		/// </summary>
		public bool HasIcon => !Icon.IsNone;

		/// <summary>
		/// Gets the localized title the tree shows.
		/// </summary>
		public LocaleKeyBase TitleKey
		{
			get;
			private set => SetProperty(ref field, value);
		} = Locale.GetConstKey(string.Empty);

		/// <summary>
		/// Gets the child nodes of this node.
		/// </summary>
		public RangeObservableCollection<HelpPageNode> Children { get; } = [];

		internal HelpPageNode(string scopeKey, string nodePath)
		{
			ScopeKey = scopeKey;
			NodePath = nodePath;
		}

		internal void SetPage(HelpPageInfo? page)
		{
			Page = page;
			RaisePropertyChanged(nameof(HasPage));
			RaisePropertyChanged(nameof(Icon));
			RaisePropertyChanged(nameof(HasIcon));
		}

		internal void SetTitle(LocaleKeyBase titleKey) => TitleKey = titleKey;
	}
}
