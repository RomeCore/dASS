using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace LLMDesktopAssistant.Controls.Charts
{
	/// <summary>
	/// A pie chart with an optional legend: as many slices as the caller has, coloured by the palette when the caller
	/// does not supply a fill.
	/// </summary>
	/// <remarks>
	/// The control owns nothing but the picture and the legend: the caller passes weights and labels, so the same
	/// chart serves a token audit, a budget or anything else that adds up to a whole. <see cref="Slices"/> is the
	/// resolved form the surface and the legend both bind to, so a slice is painted with the brush the legend shows.
	/// </remarks>
	public partial class PieChart : UserControl
	{
		/// <summary>
		/// The slices to draw, in the order they are painted.
		/// </summary>
		public static readonly StyledProperty<IReadOnlyList<PieChartItem>?> ItemsProperty =
			AvaloniaProperty.Register<PieChart, IReadOnlyList<PieChartItem>?>(nameof(Items));

		/// <summary>
		/// Whether the legend is shown next to the pie.
		/// </summary>
		public static readonly StyledProperty<bool> ShowLegendProperty =
			AvaloniaProperty.Register<PieChart, bool>(nameof(ShowLegend), defaultValue: true);

		/// <summary>
		/// The slices with their colours resolved.
		/// </summary>
		public static readonly DirectProperty<PieChart, ImmutableList<PieChartItem>> SlicesProperty =
			AvaloniaProperty.RegisterDirect<PieChart, ImmutableList<PieChartItem>>(nameof(Slices),
				chart => chart.Slices);

		private ImmutableList<PieChartItem> _slices = [];

		/// <summary>
		/// Initializes a new instance of the <see cref="PieChart"/> class.
		/// </summary>
		public PieChart()
		{
			InitializeComponent();
		}

		/// <summary>
		/// Gets or sets the slices to draw.
		/// </summary>
		public IReadOnlyList<PieChartItem>? Items
		{
			get => GetValue(ItemsProperty);
			set => SetValue(ItemsProperty, value);
		}

		/// <summary>
		/// Gets or sets a value indicating whether the legend is shown next to the pie.
		/// </summary>
		public bool ShowLegend
		{
			get => GetValue(ShowLegendProperty);
			set => SetValue(ShowLegendProperty, value);
		}

		/// <summary>
		/// Gets the slices with their colours resolved: what the surface paints and the legend lists.
		/// </summary>
		public ImmutableList<PieChartItem> Slices
		{
			get => _slices;
			private set => SetAndRaise(SlicesProperty, ref _slices, value);
		}

		/// <inheritdoc/>
		protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
		{
			base.OnPropertyChanged(change);

			if (change.Property == ItemsProperty)
				Rebuild();
		}

		/// <summary>
		/// Resolves the fills of the items into the slices both parts of the control read.
		/// </summary>
		private void Rebuild()
		{
			var items = Items;
			if (items is not { Count: > 0 })
			{
				Slices = [];
				return;
			}

			var generated = PieChartPalette.Generate(items.Count);

			Slices =
			[
				.. items.Select((item, index) => new PieChartItem{
					Amount = item.Amount,
					Fill = item.Fill ?? new SolidColorBrush(generated[index]),
					Label = item.Label,
					Value = item.Value,
					ToolTip = item.ToolTip
				})
			];
		}
	}
}
