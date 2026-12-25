using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using LLMDesktopAssistant.Web.Preview;
using Material.Icons;

namespace LLMDesktopAssistant.Controls.Links;

/// <summary>
/// The web preview card shown above or below a hovered link.
/// </summary>
internal sealed class LinkPreviewCard : UserControl, IDisposable
{
	private readonly Panel _iconHolder = new() { Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center };
	private readonly VisualIcon _defaultIcon = new() { Kind = MaterialIconKind.Globe, Width = 16, Height = 16 };
	private readonly Image _siteIcon = new() { IsVisible = false };
	private readonly Image _coverImage = new() { Classes = { "LinkPreviewCover" }, IsVisible = false };
	private readonly TextBlock _pageTitle = new() { Classes = { "LinkPreviewTitle" }, IsVisible = false };
	private readonly TextBlock _pageDescription = new() { Classes = { "LinkPreviewDescription" }, IsVisible = false };
	private readonly TextBlock _statusNote = new() { Classes = { "LinkPreviewNote" }, IsVisible = false };
	private readonly TextBlock _siteAddress = new() { Classes = { "LinkPreviewAddress" }, VerticalAlignment = VerticalAlignment.Center };
	private readonly Border _details;
	private readonly StackPanel _detailsText;
	private Bitmap? _cover;
	private Bitmap? _icon;
	private WebPreview? _shown;

	public LinkPreviewCard()
	{
		MaxWidth = 420;
		FlowDirection = FlowDirection.LeftToRight;
		_iconHolder.Children.Add(_defaultIcon);
		_iconHolder.Children.Add(_siteIcon);

		var header = new Grid
		{
			Margin = new Thickness(14, 9),
			ColumnDefinitions = new ColumnDefinitions("Auto,*"),
			ColumnSpacing = 8,
		};
		header.Children.Add(_iconHolder);
		Grid.SetColumn(_siteAddress, 1);
		header.Children.Add(_siteAddress);

		_detailsText = new StackPanel { Margin = new Thickness(14, 11), Spacing = 5 };
		_detailsText.Children.Add(_pageTitle);
		_detailsText.Children.Add(_pageDescription);
		_detailsText.Children.Add(_statusNote);

		var detailsContent = new StackPanel();
		detailsContent.Children.Add(_coverImage);
		detailsContent.Children.Add(_detailsText);

		_details = new Border
		{
			Classes = { "LinkPreviewDetails" },
			IsVisible = false,
			Child = detailsContent,
		};

		var content = new StackPanel();
		content.Children.Add(header);
		content.Children.Add(_details);

		var card = new Border
		{
			Classes = { "LinkPreviewCard" },
			Child = content,
		};

		Content = card;
	}

	/// <summary>
	/// Shows the host label of a web page while its preview is loading.
	/// </summary>
	public void ShowAddress(Uri address)
	{
		_siteAddress.Text = address.IdnHost;
		_defaultIcon.Kind = MaterialIconKind.Globe;
	}

	/// <summary>
	/// Shows preview content the host resolved itself instead of a fetched web page.
	/// </summary>
	public void ShowContent(LinkPreviewContent content)
	{
		_siteAddress.Text = content.Address;
		_defaultIcon.Kind = MaterialIconKind.HelpCircle;
		SetText(_pageTitle, content.Title);
		SetText(_pageDescription, content.Description);
		_detailsText.IsVisible = _pageTitle.IsVisible || _pageDescription.IsVisible;
		_details.IsVisible = _detailsText.IsVisible;
	}

	/// <summary>
	/// Shows the loaded web page preview.
	/// </summary>
	public void Show(WebPreview preview)
	{
		SetText(_pageTitle, preview.Title);
		SetText(_pageDescription, preview.Description);
		SetText(_statusNote, preview.Note?.Value);
		_detailsText.IsVisible = _pageTitle.IsVisible || _pageDescription.IsVisible || _statusNote.IsVisible;
		if (!ReferenceEquals(_shown?.Cover, preview.Cover))
		{
			_cover = SetImage(_coverImage, _cover, preview.Cover);
		}

		if (!ReferenceEquals(_shown?.Icon, preview.Icon))
		{
			_icon = SetImage(_siteIcon, _icon, preview.Icon);
		}

		_shown = preview;
		_defaultIcon.IsVisible = _icon is null;
		_details.IsVisible = _coverImage.IsVisible || _detailsText.IsVisible;
	}

	/// <inheritdoc />
	public void Dispose()
	{
		_cover = SetImage(_coverImage, _cover, null);
		_icon = SetImage(_siteIcon, _icon, null);
		_shown = null;
	}

	private static void SetText(TextBlock text, string? value)
	{
		text.Text = value;
		text.IsVisible = value is not null;
	}

	private static Bitmap? SetImage(Image image, Bitmap? previous, byte[]? bytes)
	{
		image.Source = null;
		previous?.Dispose();
		Bitmap? bitmap = null;
		if (bytes is not null)
		{
			using var stream = new MemoryStream(bytes, writable: false);
			bitmap = new Bitmap(stream);
		}

		image.Source = bitmap;
		image.IsVisible = bitmap is not null;
		return bitmap;
	}
}
