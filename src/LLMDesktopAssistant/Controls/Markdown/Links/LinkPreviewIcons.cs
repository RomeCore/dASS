using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media.Imaging;
using LiveMarkdown.Avalonia;
using LLMDesktopAssistant.Controls.Links;
using Material.Icons;

namespace LLMDesktopAssistant.Controls.Markdown.Links;

/// <summary>
/// Adds only decorative inlines. Icon size is fixed so a downloaded favicon does not reflow the link label.
/// </summary>
internal sealed class LinkPreviewIcons : IDisposable
{
	private readonly Dictionary<Link, Decoration> _decorations = [];
	private readonly IDisposable _registration;
	private readonly Func<string?> _getBasePath;

	public LinkPreviewIcons(MarkdownRenderer renderer, Func<string?> getBasePath)
	{
		_getBasePath = getBasePath;
		_registration = renderer.NodeHooks.Register<LinkInlineNode>(
			initialize: context =>
			{
				if (context.Node.Inline is Link link)
				{
					_decorations.Add(link, new Decoration());
				}
			},
			beforeUpdate: context =>
			{
				if (context.Node.Inline is Link link && _decorations.TryGetValue(link, out var decoration))
				{
					link.Inlines.Remove(decoration.Inline);
				}
			},
			afterUpdate: context =>
			{
				if (context.Node.Inline is not Link link || !_decorations.TryGetValue(link, out var decoration) ||
					link.Image is not null || link.HRef is not { } uri)
				{
					return;
				}

				// Restore the stable decoration after indexed child reconciliation, even on a retained node.
				var target = LinkTarget.Parse(uri.OriginalString, _getBasePath());
				if (decoration.Target != target)
				{
					decoration.Reset(target);
				}

				if (target.Kind != LinkKind.Unsupported)
				{
					link.Inlines.Insert(0, decoration.Inline);
				}
			},
			cleanup: context =>
			{
				if (context.Node.Inline is Link link && _decorations.Remove(link, out var decoration))
				{
					link.Inlines.Remove(decoration.Inline);
					decoration.Dispose();
				}
			});
	}

	public void SetFavicon(LinkTarget target, byte[] bytes)
	{
		foreach (var decoration in _decorations.Values)
		{
			if (decoration.Target == target)
			{
				decoration.SetFavicon(bytes);
			}
		}
	}

	public void Dispose() => _registration.Dispose();

	private static MaterialIconKind FileKind(string path)
	{
		return Path.GetExtension(path).ToLowerInvariant() switch
		{
			".txt" or ".md" or ".log" or ".pdf" => MaterialIconKind.FileText,
			".cmd" or ".ps1" or ".sh" => MaterialIconKind.FileCode,
			".png" or ".jpg" or ".webp" or ".gif" => MaterialIconKind.Image,
			_ => MaterialIconKind.File,
		};
	}

	private sealed class Decoration : IDisposable
	{
		public InlineUIContainer Inline { get; }
		public LinkTarget? Target { get; private set; }

		private readonly Panel _holder = new() { Width = 14, Height = 14, Margin = new Thickness(0, 0, 4, 0), IsHitTestVisible = false };
		private Bitmap? _bitmap;
		private byte[]? _iconBytes;

		public Decoration()
		{
			Inline = new InlineUIContainer(_holder);
		}

		public void Reset(LinkTarget target)
		{
			Dispose();
			Target = target;
			_holder.Children.Add(new VisualIcon
			{
				Kind = target.Kind == LinkKind.Web ? MaterialIconKind.Globe : FileKind(target.Address),
				Width = 13,
				Height = 13,
				Opacity = 0.75,
			});
		}

		public void SetFavicon(byte[] bytes)
		{
			if (ReferenceEquals(_iconBytes, bytes))
			{
				return;
			}

			using var stream = new MemoryStream(bytes, writable: false);
			var bitmap = new Bitmap(stream);
			Dispose();
			_bitmap = bitmap;
			_iconBytes = bytes;
			_holder.Children.Add(new Image { Source = bitmap });
		}

		public void Dispose()
		{
			_holder.Children.Clear();
			_bitmap?.Dispose();
			_bitmap = null;
			_iconBytes = null;
		}
	}
}
