using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using LiveMarkdown.Avalonia;

namespace LLMDesktopAssistant.LLM.MVVM.Additional.Script
{
	/// <summary>
	/// Renders one <see cref="ScriptPreviewAdditionalData"/>: the highlighted first lines of a script.
	/// </summary>
	public partial class ScriptPreviewView : UserControl
	{
		private ScriptPreviewAdditionalData? _viewModel;

		/// <summary>
		/// Initializes the view.
		/// </summary>
		public ScriptPreviewView()
		{
			InitializeComponent();
			DataContextChanged += OnDataContextChanged;
		}

		private void OnDataContextChanged(object? sender, EventArgs e)
		{
			if (_viewModel is not null)
				_viewModel.PropertyChanged -= OnViewModelPropertyChanged;

			_viewModel = DataContext as ScriptPreviewAdditionalData;

			if (_viewModel is not null)
				_viewModel.PropertyChanged += OnViewModelPropertyChanged;

			Rebuild();
		}

		private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName is nameof(ScriptPreviewAdditionalData.Code)
				or nameof(ScriptPreviewAdditionalData.Language))
			{
				// The script streams in on a background thread; the inlines belong to the UI thread.
				Dispatcher.UIThread.Post(Rebuild);
			}
		}

		private void Rebuild()
		{
			if (_viewModel is null)
				return;

			var inlines = new InlineCollection();
			var code = _viewModel.Code ?? string.Empty;
			var lines = code.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);

			for (var i = 0; i < lines.Length; i++)
			{
				inlines.Add(new Run(lines[i]));
				if (i < lines.Length - 1)
					inlines.Add(new LineBreak());
			}

			var language = _viewModel.Language;
			if (!string.IsNullOrWhiteSpace(language))
			{
				try
				{
					SyntaxHighlighting.Create(language.ToLowerInvariant())
						.FormatInlines(inlines, ScriptCodeTheme.ForLanguage(language), null);
				}
				catch
				{
					// Highlighting is decoration: an unknown grammar leaves the text plain, never the card broken.
				}
			}

			CodeTextBlock.Inlines = inlines;
		}

		private async void CopyClick(object? sender, RoutedEventArgs e)
		{
			if (_viewModel?.Code is not { Length: > 0 } code)
				return;

			if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
				return;

			await clipboard.SetTextAsync(code);
		}
	}
}
