using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace LLMDesktopAssistant.Controls.Charts
{
	/// <summary>
	/// Paints the wedges of a pie chart. The legend is the business of <see cref="PieChart"/>.
	/// </summary>
	/// <remarks>
	/// Drawn by hand rather than with a charting package: the shape is one arc per slice, and a dependency for that
	/// would be more surface than the picture is worth.
	/// </remarks>
	public class PieChartSurface : Control
	{
		/// <summary>
		/// The slices to draw, in the order they are painted.
		/// </summary>
		public static readonly StyledProperty<IReadOnlyList<PieChartItem>?> SlicesProperty =
			AvaloniaProperty.Register<PieChartSurface, IReadOnlyList<PieChartItem>?>(nameof(Slices));

		static PieChartSurface()
		{
			AffectsRender<PieChartSurface>(SlicesProperty);
		}

		/// <summary>
		/// Gets or sets the slices to draw.
		/// </summary>
		public IReadOnlyList<PieChartItem>? Slices
		{
			get => GetValue(SlicesProperty);
			set => SetValue(SlicesProperty, value);
		}

		/// <inheritdoc/>
		public override void Render(DrawingContext context)
		{
			if (Slices is not { Count: > 0 } slices)
				return;

			var total = slices.Sum(slice => slice.Amount);
			if (total <= 0)
				return;

			var radius = Math.Min(Bounds.Width, Bounds.Height) / 2 - 1;
			if (radius <= 0)
				return;

			var center = new Point(Bounds.Width / 2, Bounds.Height / 2);

			// A single slice is a circle; an arc that closes on itself would render nothing.
			if (slices.Count == 1)
			{
				context.DrawEllipse(slices[0].Fill, null, center, radius, radius);
				return;
			}

			var start = -Math.PI / 2;
			foreach (var slice in slices)
			{
				var sweep = 2 * Math.PI * slice.Amount / total;
				if (sweep <= 0)
					continue;

				var geometry = new StreamGeometry();
				using (var figure = geometry.Open())
				{
					figure.BeginFigure(center, true);
					figure.LineTo(PointAt(center, radius, start));
					figure.ArcTo(PointAt(center, radius, start + sweep), new Size(radius, radius), 0,
						sweep > Math.PI, SweepDirection.Clockwise);
					figure.EndFigure(true);
				}

				context.DrawGeometry(slice.Fill, null, geometry);
				start += sweep;
			}
		}

		private static Point PointAt(Point center, double radius, double angle) =>
			new(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle));
	}
}
