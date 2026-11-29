using Avalonia;
using Avalonia.Controls;

namespace LLMDesktopAssistant.Controls.Text
{
	public class InlineMarkupTextBlock : TextBlock
	{
		protected override Type StyleKeyOverride => typeof(TextBlock);

		/// <summary>
		/// Defines the <see cref="MarkupText"/> property.
		/// </summary>
		public static readonly StyledProperty<string?> MarkupTextProperty =
			AvaloniaProperty.Register<InlineMarkupTextBlock, string?>(
				nameof(MarkupText));

		/// <summary>
		/// Gets or sets the markup text to be displayed.
		/// </summary>
		public string? MarkupText
		{
			get => GetValue(MarkupTextProperty);
			set => SetValue(MarkupTextProperty, value);
		}

		static InlineMarkupTextBlock()
		{
			MarkupTextProperty.Changed.AddClassHandler<InlineMarkupTextBlock>((tb, e) =>
			{
				tb.Inlines = InlineMarkup.Parse(e.GetNewValue<string?>() ?? string.Empty);
			});
		}
	}
}
