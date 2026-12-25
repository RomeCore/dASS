namespace LLMDesktopAssistant.Controls.Links;

/// <summary>
/// Supplies the hover preview content for links that have no web page behind them.
/// </summary>
public interface ILinkPreviewContentProvider
{
	/// <summary>
	/// Gets the hover preview content for the specified link.
	/// </summary>
	/// <param name="href">The link target as it is written in the markdown.</param>
	/// <returns>
	/// The preview content, or <see langword="null"/> when the link does not point at a target of this provider.
	/// </returns>
	LinkPreviewContent? GetPreview(Uri href);
}
