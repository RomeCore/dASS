using Avalonia;
using Avalonia.Controls;
using Material.Icons;

namespace LLMDesktopAssistant.LLM.MVVM.Messages
{
	/// <summary>
	/// The glyph block of a tool call card: the tool's own icon with the state badge in its corner.
	/// </summary>
	/// <remarks>
	/// It owns the whole status-to-look mapping, so neither the card nor its view model carries presentation
	/// flags: the sizes follow the presence of a body and every tone is a class resolved by
	/// <c>Styles/Custom/ToolCall.axaml</c>.
	/// </remarks>
	public partial class ToolCallGlyph : UserControl
	{
		/// <summary>
		/// Identifies the <see cref="Visual"/> property.
		/// </summary>
		public static readonly StyledProperty<ToolStatusVisual?> VisualProperty =
			AvaloniaProperty.Register<ToolCallGlyph, ToolStatusVisual?>(nameof(Visual));

		/// <summary>
		/// Identifies the <see cref="Icon"/> property.
		/// </summary>
		public static readonly StyledProperty<VisualIconKind?> IconProperty =
			AvaloniaProperty.Register<ToolCallGlyph, VisualIconKind?>(nameof(Icon));

		/// <summary>
		/// Identifies the <see cref="HasStatusTitle"/> property.
		/// </summary>
		public static readonly StyledProperty<bool> HasStatusTitleProperty =
			AvaloniaProperty.Register<ToolCallGlyph, bool>(nameof(HasStatusTitle));

		/// <summary>
		/// Identifies the <see cref="Progress"/> property.
		/// </summary>
		public static readonly StyledProperty<double?> ProgressProperty =
			AvaloniaProperty.Register<ToolCallGlyph, double?>(nameof(Progress));

		/// <summary>
		/// Identifies the <see cref="Minimum"/> property.
		/// </summary>
		public static readonly StyledProperty<double> MinimumProperty =
			AvaloniaProperty.Register<ToolCallGlyph, double>(nameof(Minimum), 0.0);

		/// <summary>
		/// Identifies the <see cref="Maximum"/> property.
		/// </summary>
		public static readonly StyledProperty<double> MaximumProperty =
			AvaloniaProperty.Register<ToolCallGlyph, double>(nameof(Maximum), 1.0);

		private string? _heroTone;
		private string? _badgeKind;
		private readonly bool _ready;

		/// <summary>
		/// Initializes a new instance of the <see cref="ToolCallGlyph"/> class.
		/// </summary>
		public ToolCallGlyph()
		{
			InitializeComponent();
			_ready = true;
			Refresh();
		}

		/// <summary>
		/// Gets or sets the look of the current state.
		/// </summary>
		public ToolStatusVisual? Visual
		{
			get => GetValue(VisualProperty);
			set => SetValue(VisualProperty, value);
		}

		/// <summary>
		/// Gets or sets the tool's own glyph; the identity half of the block.
		/// </summary>
		public VisualIconKind? Icon
		{
			get => GetValue(IconProperty);
			set => SetValue(IconProperty, value);
		}

		/// <summary>
		/// Gets or sets whether the header has a status line under the title, which decides the size of the
		/// block: two lines need the taller glyph, one line reads better with the compact one.
		/// </summary>
		public bool HasStatusTitle
		{
			get => GetValue(HasStatusTitleProperty);
			set => SetValue(HasStatusTitleProperty, value);
		}

		/// <summary>
		/// Gets or sets the progress of the call, or <see langword="null"/> for an indeterminate one.
		/// </summary>
		public double? Progress
		{
			get => GetValue(ProgressProperty);
			set => SetValue(ProgressProperty, value);
		}

		/// <summary>
		/// Gets or sets the minimum of the progress range.
		/// </summary>
		public double Minimum
		{
			get => GetValue(MinimumProperty);
			set => SetValue(MinimumProperty, value);
		}

		/// <summary>
		/// Gets or sets the maximum of the progress range.
		/// </summary>
		public double Maximum
		{
			get => GetValue(MaximumProperty);
			set => SetValue(MaximumProperty, value);
		}

		/// <inheritdoc/>
		protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
		{
			base.OnPropertyChanged(change);

			if (!_ready)
				return;

			if (change.Property == VisualProperty || change.Property == IconProperty
				|| change.Property == HasStatusTitleProperty || change.Property == ProgressProperty
				|| change.Property == MinimumProperty || change.Property == MaximumProperty)
				Refresh();
		}

		/// <summary>
		/// Applies the sizes, the badge content and the class names of the current state.
		/// </summary>
		private void Refresh()
		{
			var tall = HasStatusTitle;
			var box = tall ? 30.0 : 26.0;
			var glyphSize = tall ? 24.0 : 20.0;
			var badgeSize = tall ? 14.0 : 12.0;
			var badgeGlyphSize = tall ? 10.0 : 8.0;

			Box.Width = box;
			Box.Height = box;

			HeroGlyph.Width = glyphSize;
			HeroGlyph.Height = glyphSize;
			HeroGlyph.Kind = Icon;

			Badge.Width = badgeSize;
			Badge.Height = badgeSize;

			BadgeGlyph.Width = badgeGlyphSize;
			BadgeGlyph.Height = badgeGlyphSize;

			Ring.Width = badgeSize;
			Ring.Height = badgeSize;

			var visual = Visual;

			BadgeGlyph.Kind = visual?.Badge switch
			{
				ToolBadgeKind.Dot => MaterialIconKind.Circle,
				ToolBadgeKind.Hourglass => MaterialIconKind.Hourglass,
				ToolBadgeKind.Question => MaterialIconKind.QuestionMark,
				ToolBadgeKind.Check => MaterialIconKind.Check,
				ToolBadgeKind.Alert => MaterialIconKind.Alert,
				ToolBadgeKind.Close => MaterialIconKind.Close,
				ToolBadgeKind.Cancel => MaterialIconKind.Cancel,
				ToolBadgeKind.Interrupted => MaterialIconKind.AlertOutline,
				_ => null
			};

			var busy = visual?.IsBusy == true;
			var dripping = visual?.Badge is ToolBadgeKind.Dot;

			BadgeGlyph.IsVisible = !busy && !dripping;
			Ring.IsVisible = busy;

			// The class carries the animation: an idle badge must not keep a clock running.
			Drip.IsVisible = dripping;
			Drip.Classes.Set("dripping", dripping);
			Ring.Minimum = Minimum;
			Ring.Maximum = Maximum;
			Ring.IsIndeterminate = Progress is null;

			if (Progress is { } value)
				Ring.Value = value;

			SetClass(HeroGlyph.Classes, ref _heroTone, ToneClass(visual?.Hero ?? ToolTextTone.Secondary));
			SetClass(Badge.Classes, ref _badgeKind, visual?.Badge.ToString().ToLowerInvariant());
		}

		/// <summary>
		/// Returns the class name of a text tone, or <see langword="null"/> for the neutral one the base style
		/// already sets.
		/// </summary>
		/// <param name="tone">The tone of the text.</param>
		private static string? ToneClass(ToolTextTone tone) => tone switch
		{
			ToolTextTone.Primary => "primary",
			ToolTextTone.Tertiary => "tertiary",
			_ => null
		};

		/// <summary>
		/// Swaps one state class for another, so no stale class survives a transition.
		/// </summary>
		/// <param name="classes">The class list of the element.</param>
		/// <param name="current">The class this method set last time.</param>
		/// <param name="next">The class to set now, or <see langword="null"/> for none.</param>
		private static void SetClass(IList<string> classes, ref string? current, string? next)
		{
			if (current == next)
				return;

			if (current is not null)
				classes.Remove(current);

			if (next is not null)
				classes.Add(next);

			current = next;
		}
	}
}
