using Avalonia.Media;

namespace LLMDesktopAssistant.Controls.Charts
{
	/// <summary>
	/// One slice of a pie chart, as the caller describes it.
	/// </summary>
	/// <remarks>
	/// <see cref="Fill"/> is optional: a slice without a colour takes the next colour of
	/// <see cref="PieChartPalette"/>, so a caller that only has numbers does not have to invent a palette.
	/// The label and the value are objects so that a localized key renders as its text without the chart knowing
	/// anything about localization.
	/// </remarks>
	public sealed class PieChartItem
	{
		/// <summary>
		/// Gets the weight of the slice. Zero and negative slices are not drawn.
		/// </summary>
		public double Amount { get; init; }

		/// <summary>
		/// Gets the fill of the slice, or <see langword="null"/> to take the generated one.
		/// </summary>
		public IBrush? Fill { get; init; }

		/// <summary>
		/// Gets the label shown next to the swatch in the legend.
		/// </summary>
		public object? Label { get; init; }

		/// <summary>
		/// Gets the value shown at the end of the legend line, for example a cost and a share.
		/// </summary>
		public object? Value { get; init; }

		/// <summary>
		/// Gets the tooltip of the legend line.
		/// </summary>
		public object? ToolTip { get; init; }
	}
}
