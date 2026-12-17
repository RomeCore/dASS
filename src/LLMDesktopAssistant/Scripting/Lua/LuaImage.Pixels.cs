using AsyncLua;
using AsyncLua.Values;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// Pixel-level drawing of <see cref="LuaImage"/>: direct reads and writes plus the two per-pixel fill loops.
	/// </summary>
	public sealed partial class LuaImage
	{
		/// <summary>
		/// Fills the whole image with one colour, transparent when none is given.
		/// </summary>
		public void Clear(string? color = null)
		{
			var pixels = Pixels;
			var fill = color is null ? new Rgba32(0, 0, 0, 0) : ReadColor(new LuaValue(color), "image:clear(color)");

			pixels.ProcessPixelRows(accessor =>
			{
				for (var y = 0; y < accessor.Height; y++)
					accessor.GetRowSpan(y).Fill(fill);
			});

			Revision++;
		}

		public void Clear(byte r, byte g, byte b, byte a = 255)
		{
			var pixels = Pixels;
			var fill = new Rgba32(r, g, b, a);

			pixels.ProcessPixelRows(accessor =>
			{
				for (var y = 0; y < accessor.Height; y++)
					accessor.GetRowSpan(y).Fill(fill);
			});

			Revision++;
		}

		/// <summary>
		/// Writes one pixel.
		/// </summary>
		public void SetPixel(int x, int y, string color)
		{
			var pixels = Pixels;
			ValidatePoint(pixels, x, y, "image:set_pixel(x, y, color)");
			pixels[x, y] = ReadColor(new LuaValue(color), "image:set_pixel(x, y, color)");
			Revision++;
		}

		/// <summary>
		/// Writes one pixel.
		/// </summary>
		public void SetPixel(int x, int y, byte r, byte g, byte b, byte a = 255)
		{
			var pixels = Pixels;
			ValidatePoint(pixels, x, y, "image:set_pixel(x, y, r, g, b, [a])");
			pixels[x, y] = new Rgba32(r, g, b, a);
			Revision++;
		}

		/// <summary>
		/// Reads one pixel as "#rrggbbaa".
		/// </summary>
		public LuaValue[] GetPixel(int x, int y, string mode = "hex")
		{
			var pixels = Pixels;
			ValidatePoint(pixels, x, y, "image:get_pixel(x, y)");
			var pixel = pixels[x, y];
			if (mode == "tuple")
				return [new LuaValue(pixel.R), new LuaValue(pixel.G), new LuaValue(pixel.B), new LuaValue(pixel.A)];
			return [new LuaValue(ToHex(pixels[x, y]))];
		}

		/// <summary>
		/// Fills a rectangle of pixels from a callback that returns a colour string per coordinate.
		/// </summary>
		/// <remarks>
		/// One Lua call per pixel: the callback sees absolute image coordinates and the pixel's current colour, and
		/// returns a colour string, or <see langword="nil"/> to leave the pixel untouched. It must not mutate this image.
		/// </remarks>
		public void Paint(LuaCallingContext context, LuaFunction function, LuaTable? options = null)
		{
			const string call = "image:paint(fn, options)";
			var pixels = Pixels;
			var region = ReadPixelRegion(options, pixels.Width, pixels.Height, call);
			var mode = options?.Get<string>("mode") ?? "hex";
			var changed = false;

			if (mode == "tuple")
				pixels.ProcessPixelRows(accessor =>
				{
					for (var y = region.Top; y < region.Bottom; y++)
					{
						var row = accessor.GetRowSpan(y);
						for (var x = region.Left; x < region.Right; x++)
						{
							var current = row[x];
							var returned = function.Invoke(context,
								new LuaValue(x), new LuaValue(y),
								new LuaValue(current.R), new LuaValue(current.G),
								new LuaValue(current.B), new LuaValue(current.A));
							if (returned.Length == 0 || returned[0].IsNil)
								continue;

							row[x] = ReadChannels(returned, call);
							changed = true;
						}
					}
				});
			else
				pixels.ProcessPixelRows(accessor =>
				{
					for (var y = region.Top; y < region.Bottom; y++)
					{
						var row = accessor.GetRowSpan(y);
						for (var x = region.Left; x < region.Right; x++)
						{
							var returned = function.Invoke(context, new LuaValue(x), new LuaValue(y), new LuaValue(ToHex(row[x])));
							if (returned.Length == 0 || returned[0].IsNil)
								continue;

							row[x] = ReadColor(returned[0], call);
							changed = true;
						}
					}
				});

			if (changed)
				Revision++;
		}

		/// <summary>
		/// Reads <c>options.rect = { x, y, width, height }</c> in pixels, defaulting to the whole image.
		/// </summary>
		private static Rectangle ReadPixelRegion(LuaTable? options, int width, int height, string call)
		{
			var rectValue = options?.Get("rect") ?? LuaValue.Nil;
			if (rectValue.Type != LuaType.Table)
				return new Rectangle(0, 0, width, height);

			var rect = rectValue.AsTableUnsafe();

			var x = ReadOption(rect, "x", 0);
			var y = ReadOption(rect, "y", 0);
			var regionWidth = ReadOption(rect, "width", width);
			var regionHeight = ReadOption(rect, "height", height);

			if (regionWidth <= 0 || regionHeight <= 0 || x < 0 || y < 0
				|| x + regionWidth > width || y + regionHeight > height)
			{
				throw new LuaRuntimeException(
					$"{call}: rect {{ x = {x}, y = {y}, width = {regionWidth}, height = {regionHeight} }} does not fit the {width}x{height} image.");
			}

			return new Rectangle(x, y, regionWidth, regionHeight);
		}

		/// <summary>
		/// Reads the RGBA channels a <c>map</c> callback returned, one byte each, three values meaning an opaque pixel.
		/// </summary>
		private static Rgba32 ReadChannels(LuaValue[] returned, string call)
		{
			if (returned.Length < 3
				|| returned[0].Type != LuaType.Number
				|| returned[1].Type != LuaType.Number
				|| returned[2].Type != LuaType.Number)
			{
				throw new LuaRuntimeException(
					$"{call}: fn must return r, g, b[, a] as numbers in 0..255, or nothing to keep the pixel.");
			}

			var alpha = returned.Length > 3 && returned[3].Type == LuaType.Number ? returned[3].AsNumber() : 255.0;
			return new Rgba32(
				ReadChannel(returned[0].AsNumber()),
				ReadChannel(returned[1].AsNumber()),
				ReadChannel(returned[2].AsNumber()),
				ReadChannel(alpha));
		}

		/// <summary>
		/// Rounds a channel into one byte.
		/// </summary>
		private static byte ReadChannel(double value)
			=> (byte)Math.Clamp(Math.Round(value), 0.0, 255.0);

		/// <summary>
		/// Reads an integer option of a rectangle, truncating a fractional value.
		/// </summary>
		private static int ReadOption(LuaTable? table, string key, int fallback)
		{
			var value = table?.Get(key) ?? LuaValue.Nil;
			return value.TryRead(out double number) ? (int)number : fallback;
		}

		/// <summary>
		/// Reads a floating point option, defaulting to the given fallback.
		/// </summary>
		private static double ReadDouble(LuaTable? table, string key, double fallback)
		{
			var value = table?.Get(key) ?? LuaValue.Nil;
			return value.TryRead(out double number) ? number : fallback;
		}

		/// <summary>
		/// Rejects a coordinate outside the image instead of silently clamping it.
		/// </summary>
		private static void ValidatePoint(Image<Rgba32> pixels, int x, int y, string call)
		{
			if (x < 0 || y < 0 || x >= pixels.Width || y >= pixels.Height)
				throw new LuaRuntimeException($"{call}: point ({x}, {y}) is outside the {pixels.Width}x{pixels.Height} image.");
		}
	}
}
