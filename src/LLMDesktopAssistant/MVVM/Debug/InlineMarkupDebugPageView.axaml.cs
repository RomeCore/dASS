using Avalonia.Controls;

namespace LLMDesktopAssistant.MVVM.Debug;

/// <summary>
/// Debug page for <see cref="LLMDesktopAssistant.Controls.Text.InlineMarkupTextBlock"/>: a live playground over
/// <c>InlineMarkup.Parse</c> plus a catalogue of every construct the grammar accepts or rejects.
/// </summary>
public partial class InlineMarkupDebugPageView : UserControl
{
	public InlineMarkupDebugPageView()
	{
		InitializeComponent();
	}
}
