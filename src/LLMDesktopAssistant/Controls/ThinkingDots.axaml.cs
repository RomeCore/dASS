using Avalonia;
using Avalonia.Controls;

namespace LLMDesktopAssistant.Controls
{
	/// <summary>
	/// A row of three dots whose brightness travels along it: each dot breathes once per cycle, one third
	/// of the cycle apart, so the bright dot moves with a light crossfade.
	/// </summary>
	/// <remarks>
	/// The dots are authored in design units and scaled by <see cref="TemplatedControl.FontSize"/>, so the
	/// indicator follows the accessibility type scale instead of pinning a literal size. The colour comes from
	/// the inherited foreground, so the host decides it.
	/// </remarks>
	public partial class ThinkingDots : UserControl
	{
		/// <summary>
		/// The dot diameter as a fraction of the font size the row is sized from.
		/// </summary>
		private const double dotPerFontPixel = 0.5;

		/// <summary>
		/// Initializes the row and sizes it for the current font.
		/// </summary>
		public ThinkingDots()
		{
			InitializeComponent();
			UpdateScale();
		}

		/// <inheritdoc/>
		protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
		{
			base.OnPropertyChanged(change);

			if (change.Property == FontSizeProperty)
				UpdateScale();
		}

		/// <summary>
		/// Fits the design canvas to the current font size.
		/// </summary>
		private void UpdateScale()
		{
			var fontSize = FontSize > 0 ? FontSize : 14;
			Scaler.Height = fontSize * dotPerFontPixel;
		}
	}
}
