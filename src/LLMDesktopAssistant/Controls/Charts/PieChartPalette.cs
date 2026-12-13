using Avalonia.Media;

namespace LLMDesktopAssistant.Controls.Charts
{
	/// <summary>
	/// Generates the colours of a pie: as many distinct hues as there are slices, in a stable order.
	/// </summary>
	/// <remarks>
	/// The hues are spread by the golden angle, so neighbouring slices never look alike and a fifth slice does not
	/// force the first four to change colour. Saturation and lightness stay in the middle of the range, which is what
	/// lets one palette read on both a light and a dark theme.
	/// </remarks>
	public static class PieChartPalette
	{
		private const double goldenAngle = 137.50776405003785;

		/// <summary>
		/// Generates one colour per slice.
		/// </summary>
		/// <param name="count">How many colours are needed.</param>
		/// <param name="startHue">The hue the first slice gets, in degrees.</param>
		/// <returns>The colours, in slice order.</returns>
		public static ImmutableList<Color> Generate(int count, double startHue = 205)
		{
			List<Color> colors = [];

			for (var index = 0; index < count; index++)
			{
				var hue = (startHue + index * goldenAngle) % 360d;
				colors.Add(FromHsl(hue, 0.55, 0.58));
			}

			return [.. colors];
		}

		/// <summary>
		/// Converts one HSL colour to RGB.
		/// </summary>
		/// <param name="hue">The hue, in degrees.</param>
		/// <param name="saturation">The saturation, from 0 to 1.</param>
		/// <param name="lightness">The lightness, from 0 to 1.</param>
		/// <returns>The colour.</returns>
		private static Color FromHsl(double hue, double saturation, double lightness)
		{
			var chroma = (1 - Math.Abs(2 * lightness - 1)) * saturation;
			var segment = hue / 60d;
			var second = chroma * (1 - Math.Abs(segment % 2 - 1));

			var (red, green, blue) = (int)segment switch
			{
				0 => (chroma, second, 0d),
				1 => (second, chroma, 0d),
				2 => (0d, chroma, second),
				3 => (0d, second, chroma),
				4 => (second, 0d, chroma),
				_ => (chroma, 0d, second)
			};

			var match = lightness - chroma / 2;
			return Color.FromRgb(
				(byte)Math.Round((red + match) * 255),
				(byte)Math.Round((green + match) * 255),
				(byte)Math.Round((blue + match) * 255));
		}
	}
}
