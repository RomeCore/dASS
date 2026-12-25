using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LiveMarkdown.Avalonia;
using LLMDesktopAssistant.Controls.Links;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Services.Instances;
using LLMDesktopAssistant.Web.Preview;
using Serilog;

namespace LLMDesktopAssistant.Controls.Markdown.Links;

/// <summary>
/// Host-owned link interaction shared by the sample renderer and dedicated playgrounds.
/// One menu and one delayed path tooltip are retained per renderer, not per link.
/// </summary>
internal sealed class MarkdownLinkInteraction : IDisposable
{
	private readonly Control _owner;
	private readonly MarkdownRenderer _renderer;
	private readonly LinkActions _actions;
	private readonly LinkPreviewIcons _icons;
	private readonly LinkPreviewService? _previews;
	private readonly Func<string?> _getBasePath;
	private readonly Func<ILinkPreviewContentProvider?> _getContentPreviewProvider;
	private readonly CancellationTokenSource _lifetime = new();
	private readonly DispatcherTimer _hoverTimer = new(DispatcherPriority.Default);
	private readonly Popup _tooltip = new() { Placement = PlacementMode.BottomEdgeAlignedLeft, IsHitTestVisible = false };
	private readonly ContextMenu _menu = new();
	private readonly ContextMenu? _previousMenu;
	private MarkdownTextBlock? _hoverBlock;
	private Link? _hoverLink;
	private Point _pointerPosition;
	private bool _isPointerDown;
	private bool _isDisposed;

	private LinkPreviewCard? _card;
	private Link? _cardLink;
	private CancellationTokenSource? _previewWait;

	public MarkdownLinkInteraction(Control owner, MarkdownRenderer renderer, LinkPreviewService? previews,
		Func<string?> getBasePath, Func<ILinkPreviewContentProvider?> getContentPreviewProvider)
	{
		_owner = owner;
		_renderer = renderer;
		_previews = previews;
		_getBasePath = getBasePath;
		_getContentPreviewProvider = getContentPreviewProvider;
		_actions = new LinkActions(owner);
		_icons = new LinkPreviewIcons(renderer, getBasePath);
		_previousMenu = renderer.LinkContextMenu;
		// PlacementTarget positions a popup; logical ownership also supplies its theme and template.
		((ISetLogicalParent)_tooltip).SetParent(owner);
		_tooltip.Closed += HandlePopupClosed;
		_menu.DataContextChanged += HandleMenuTargetChanged;
		_menu.Closed += HandleMenuClosed;
		_hoverTimer.Tick += HandleHoverTimer;
		renderer.LinkContextMenu = _menu;
		renderer.LinkPointerOverChanged += HandleHoverChanged;
		renderer.AddHandler(InputElement.PointerMovedEvent, HandlePointerMoved, RoutingStrategies.Tunnel);
		owner.AddHandler(InputElement.PointerPressedEvent, HandlePointerPressed, RoutingStrategies.Tunnel);
		owner.AddHandler(ScrollViewer.ScrollChangedEvent, HandleScrollChanged);
		owner.AddHandler(InputElement.KeyDownEvent, HandlePreviewKeyDown, RoutingStrategies.Tunnel);
		owner.AddHandler(InputElement.PointerWheelChangedEvent, HandlePointerWheel, RoutingStrategies.Tunnel);
	}

	/// <summary>
	/// Handles a click on a parsed link target; unsupported schemes are left to the generic opener.
	/// </summary>
	public bool TryHandleLinkClick(Uri href)
	{
		var target = LinkTarget.Parse(href.OriginalString, _getBasePath());
		if (target.Kind == LinkKind.Unsupported)
		{
			return false;
		}

		var action = target.Kind == LinkKind.Local ? LinkAction.Reveal : LinkAction.Open;
		_ = ExecuteAsync(target, action, null);
		return true;
	}

	private async Task ExecuteAsync(LinkTarget target, LinkAction action, string? label)
	{
		HideTooltip();
		var result = await _actions.ExecuteAsync(target, action, label ?? string.Empty, _lifetime.Token);
		if (_isDisposed)
		{
			return;
		}

		if (result.Status is LinkOperationStatus.Failed or LinkOperationStatus.Unavailable)
		{
			ServiceRegistry.Provider?.GetService<IToastService>()
				?.ShowError(Locale.GetKey("message.link.failed.title").Value, result.Message.Value);
		}
	}

	private void HandleMenuTargetChanged(object? sender, EventArgs e)
	{
		HideTooltip();
		// Programmatic ContextMenu.Open does not raise Opening. The renderer assigns its
		// clicked Link immediately before opening, so this remains lazy and runs before layout.
		MenuTarget? menuTarget = _menu.DataContext switch
		{
			Link { HRef: { } href } link => new MenuTarget(LinkTarget.Parse(href.OriginalString, _getBasePath()), string.Concat(link.Inlines.Select(GetText))),
			MenuTarget reference => reference,
			_ => null
		};
		if (menuTarget is null)
		{
			_menu.ItemsSource = null;
			return;
		}

		var target = menuTarget.Target;
		var label = menuTarget.Label;
		var items = new List<object>();
		if (target.Kind == LinkKind.Local)
		{
			items.Add(Item(Locale.Get("message.link.menu.reveal"), LinkAction.Reveal));
			items.Add(Item(
				Locale.Get(LinkActions.HasExecutionExtension(target.Address) ? "message.link.menu.run" : "message.link.menu.open"),
				LinkAction.Open));
			items.Add(Item(Locale.Get("message.link.menu.open_with"), LinkAction.OpenWith));
			items.Add(Item(Locale.Get("message.link.menu.save_as"), LinkAction.SaveAs));
			items.Add(new Separator());
			items.Add(Item(Locale.Get("message.link.menu.reveal_parent"), LinkAction.RevealParent));
		}
		else if (target.Kind == LinkKind.Web)
		{
			items.Add(Item(Locale.Get("message.link.menu.open_browser"), LinkAction.Open));
		}

		items.Add(Item(
			Locale.Get(target.Kind == LinkKind.Local ? "message.link.menu.copy_path" : "message.link.menu.copy_address"),
			LinkAction.CopyAddress));
		items.Add(Item(Locale.Get("message.link.menu.copy_text"), LinkAction.CopyText));
		_menu.ItemsSource = items;

		MenuItem Item(string title, LinkAction action)
		{
			var item = new MenuItem { Header = title };
			item.Click += async (_, _) => await ExecuteAsync(target, action, label);
			return item;
		}
	}

	private void HandleMenuClosed(object? sender, RoutedEventArgs e)
	{
		// A recycled message must not be retained through the last context menu's DataContext.
		_menu.DataContext = null;
	}

	private static string GetText(Inline inline)
	{
		return inline switch
		{
			Run run => run.Text ?? string.Empty,
			Span span => string.Concat(span.Inlines.Select(GetText)),
			LineBreak => Environment.NewLine,
			_ => string.Empty
		};
	}

	private void HandlePointerMoved(object? sender, PointerEventArgs e)
	{
		_pointerPosition = e.GetPosition(_renderer);
		var properties = e.GetCurrentPoint(_renderer).Properties;
		_isPointerDown = properties.IsLeftButtonPressed || properties.IsRightButtonPressed || properties.IsMiddleButtonPressed;
		if (!_tooltip.IsOpen)
		{
			StartHoverTimer();
		}
	}

	private void HandlePointerPressed(object? sender, PointerPressedEventArgs e)
	{
		_isPointerDown = true;
		HideTooltip();
	}

	private void HandleScrollChanged(object? sender, ScrollChangedEventArgs e) => HideTooltip();

	private void HandleHoverChanged(object? sender, RoutedEventArgs e)
	{
		if (e.Source is not MarkdownTextBlock block)
		{
			return;
		}

		var link = block.PointerOverLink;
		if (ReferenceEquals(_hoverLink, link) || link is null && !ReferenceEquals(_hoverBlock, block))
		{
			return;
		}

		HideTooltip();
		_hoverBlock = link is null ? null : block;
		_hoverLink = link;
		StartHoverTimer();
	}

	private void StartHoverTimer()
	{
		if (_hoverTimer.IsEnabled || _isPointerDown || _menu.IsOpen || _hoverLink?.HRef is not { } href)
		{
			return;
		}

		var hasWebPreview = _previews is not null && LinkTarget.Parse(href.OriginalString, _getBasePath()).Kind == LinkKind.Web;
		var hasContentPreview = !hasWebPreview && _getContentPreviewProvider()?.GetPreview(href) is not null;
		_hoverTimer.Interval = TimeSpan.FromMilliseconds(hasWebPreview || hasContentPreview ? 150 : 500);
		_hoverTimer.Start();
	}

	private void HandleHoverTimer(object? sender, EventArgs e)
	{
		_hoverTimer.Stop();
		if (_hoverBlock is not { IsEffectivelyVisible: true } block || _hoverLink is not { HRef: { } href } link ||
			!ReferenceEquals(block.PointerOverLink, link) || block.GetInlineGeometry(link) is not { Rects.Count: > 0 } geometry)
		{
			return;
		}

		var target = LinkTarget.Parse(href.OriginalString, _getBasePath());
		var position = _renderer.TranslatePoint(_pointerPosition, block);
		var anchor = geometry.Rects.FirstOrDefault(rect => position is { } point && rect.Contains(point));
		if (anchor == default)
		{
			anchor = geometry.Rects[0];
		}

		if (target.Kind == LinkKind.Web && _previews is { } previews)
		{
			ShowWebPreview(block, link, target, anchor, previews);
			return;
		}

		if (_getContentPreviewProvider()?.GetPreview(href) is { } content)
		{
			ShowContentPreview(block, link, anchor, content);
			return;
		}

		_tooltip.ShouldUseOverlayLayer = false;
		_tooltip.Placement = PlacementMode.BottomEdgeAlignedLeft;
		_tooltip.ClearValue(Popup.PlacementConstraintAdjustmentProperty);
		var text = target.Kind switch
		{
			LinkKind.Local when target.IsNetworkPath => Locale.GetFormattedKey("message.link.hover.network", target.Address).Value,
			LinkKind.Local => target.Address,
			LinkKind.Web => $"{new Uri(target.Address).Host}\n{target.Address}",
			_ => Locale.GetFormattedKey("message.link.hover.unsupported", target.Reason?.Value, target.Address).Value
		};
		_tooltip.Child = new Border
		{
			Classes = { "LinkHoverTooltip" },
			Child = new TextBlock { Classes = { "LinkHoverText" }, Text = text }
		};
		_tooltip.PlacementTarget = block;
		_tooltip.PlacementRect = anchor;
		_tooltip.IsOpen = true;
	}

	private void HideTooltip()
	{
		_hoverTimer.Stop();
		_tooltip.IsOpen = false;
		ReleasePreviewCard();
	}

	private void ShowWebPreview(MarkdownTextBlock block, Link link, LinkTarget target, Rect anchor, LinkPreviewService previews)
	{
		var address = new Uri(target.Address);
		var cached = previews.GetCached(address);
		var card = CreatePreviewCard(block);
		_card = card;
		_cardLink = link;
		link.PropertyChanged += HandleCardLinkChanged;
		card.ShowAddress(address);
		OpenPreviewCard(block, anchor, card);
		if (cached is not null)
		{
			ApplyPreview(card, target, cached);
		}
		else
		{
			_ = LoadPreviewAsync(card, link, target, address, previews);
		}
	}

	private void ShowContentPreview(MarkdownTextBlock block, Link link, Rect anchor, LinkPreviewContent content)
	{
		var card = CreatePreviewCard(block);
		_card = card;
		_cardLink = link;
		link.PropertyChanged += HandleCardLinkChanged;
		card.ShowContent(content);
		OpenPreviewCard(block, anchor, card);
	}

	private static LinkPreviewCard CreatePreviewCard(Control block)
	{
		var topLevel = TopLevel.GetTopLevel(block);
		return new LinkPreviewCard
		{
			Width = Math.Min(410, Math.Max(0, (topLevel?.ClientSize.Width ?? 426) - 16)),
		};
	}

	private void OpenPreviewCard(Control block, Rect anchor, LinkPreviewCard card)
	{
		var topLevel = TopLevel.GetTopLevel(block);
		// Keep placement within the window without opening a separate native popup.
		_tooltip.ShouldUseOverlayLayer = true;
		// Pick the side using the expanded card, so loading a cover does not suddenly flip the popup.
		var anchorOnWindow = topLevel is null ? null : block.TranslatePoint(anchor.BottomLeft, topLevel);
		var placeAbove = topLevel is not null && anchorOnWindow is { } location &&
			topLevel.ClientSize.Height - location.Y < 320 && location.Y > topLevel.ClientSize.Height / 2;
		_tooltip.Placement = placeAbove ? PlacementMode.TopEdgeAlignedLeft : PlacementMode.BottomEdgeAlignedLeft;
		_tooltip.PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.SlideX | PopupPositionerConstraintAdjustment.SlideY;
		_tooltip.Child = card;
		_tooltip.PlacementTarget = block;
		_tooltip.PlacementRect = anchor;
		_tooltip.IsOpen = true;
	}

	private async Task LoadPreviewAsync(LinkPreviewCard card, Link link, LinkTarget target, Uri address, LinkPreviewService previews)
	{
		using var wait = new CancellationTokenSource();
		var token = wait.Token;
		_previewWait = wait;
		try
		{
			var progress = new Progress<WebPreview>(preview =>
			{
				if (_previewWait?.Token == token && IsCurrent())
				{
					ApplyPreview(card, target, preview);
				}
			});
			var preview = await previews.GetAsync(address, token, progress);
			if (IsCurrent())
			{
				_previewWait = null;
				ApplyPreview(card, target, preview);
			}
		}
		catch (OperationCanceledException) when (wait.IsCancellationRequested)
		{
		}
		catch (Exception exception)
		{
			Log.Error(exception, "Link preview failed: {Address}", address);
		}
		finally
		{
			if (ReferenceEquals(_previewWait, wait))
			{
				_previewWait = null;
			}
		}

		bool IsCurrent()
		{
			return !token.IsCancellationRequested && ReferenceEquals(_card, card) &&
				link.HRef is { } href && LinkTarget.Parse(href.OriginalString, _getBasePath()) == target;
		}
	}

	private void ApplyPreview(LinkPreviewCard card, LinkTarget target, WebPreview preview)
	{
		card.Show(preview);
		if (preview.Icon is { } icon)
		{
			_icons.SetFavicon(target, icon);
		}
	}

	private void HandlePreviewKeyDown(object? sender, KeyEventArgs e)
	{
		if (_card is null || e.Key != Key.Escape)
		{
			return;
		}

		HideTooltip();
		e.Handled = true;
	}

	private void HandlePopupClosed(object? sender, EventArgs e) => ReleasePreviewCard();

	private void HandlePointerWheel(object? sender, PointerWheelEventArgs e) => HideTooltip();

	private void HandleCardLinkChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
	{
		if (e.Property == Link.HRefProperty)
		{
			HideTooltip();
		}
	}

	private void ReleasePreviewCard()
	{
		_previewWait?.Cancel();
		_previewWait = null;
		if (_cardLink is { } link)
		{
			link.PropertyChanged -= HandleCardLinkChanged;
			_cardLink = null;
		}

		if (_card is { } card)
		{
			_card = null;
			card.Dispose();
		}

		_tooltip.Child = null;
		_tooltip.PlacementTarget = null;
	}

	/// <inheritdoc />
	public void Dispose()
	{
		if (_isDisposed)
		{
			return;
		}

		_isDisposed = true;
		_lifetime.Cancel();
		_hoverTimer.Stop();
		HideTooltip();
		_menu.Close();
		((ISetLogicalParent)_tooltip).SetParent(null);
		_tooltip.Closed -= HandlePopupClosed;
		_menu.DataContextChanged -= HandleMenuTargetChanged;
		_menu.Closed -= HandleMenuClosed;
		_hoverTimer.Tick -= HandleHoverTimer;
		_renderer.LinkPointerOverChanged -= HandleHoverChanged;
		_renderer.RemoveHandler(InputElement.PointerMovedEvent, HandlePointerMoved);
		_icons.Dispose();
		_owner.RemoveHandler(InputElement.PointerPressedEvent, HandlePointerPressed);
		_owner.RemoveHandler(ScrollViewer.ScrollChangedEvent, HandleScrollChanged);
		_owner.RemoveHandler(InputElement.KeyDownEvent, HandlePreviewKeyDown);
		_owner.RemoveHandler(InputElement.PointerWheelChangedEvent, HandlePointerWheel);
		if (ReferenceEquals(_renderer.LinkContextMenu, _menu))
		{
			_renderer.LinkContextMenu = _previousMenu;
		}

		_lifetime.Dispose();
	}

	private sealed record MenuTarget(LinkTarget Target, string Label);
}
