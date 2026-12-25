namespace LLMDesktopAssistant.Controls.Links;

/// <summary>
/// The hover preview content of a link the host resolves itself instead of fetching a web page.
/// </summary>
/// <param name="Address">The short label shown in the card header, for example the target page path.</param>
/// <param name="Title">The title of the target, for example the first heading of a help page.</param>
/// <param name="Description">The one-line summary of the target.</param>
public sealed record LinkPreviewContent(string Address, string? Title, string? Description);
