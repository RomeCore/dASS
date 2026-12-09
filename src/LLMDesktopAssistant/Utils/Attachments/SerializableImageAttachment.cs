using System.Text.Json.Serialization;
using LiteDB;
using RCLargeLanguageModels.Messages.Attachments;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Webp;

namespace LLMDesktopAssistant.Utils.Attachments
{
	public class SerializableImageAttachment : IImageAttachment
	{
		/// <summary>
		/// The URL of the image. Can be a base64-data url or a regular URL.
		/// </summary>
		public string Url { get; }

		/// <summary>
		/// Creates a new instance of the <see cref="SerializableImageAttachment"/> class.
		/// </summary>
		/// <param name="url">The URL of the image. Can be a base64-data url or a regular URL.</param>
		/// <exception cref="ArgumentNullException">Thrown if the url parameter is null.</exception>
		[JsonConstructor]
		[BsonCtor]
		public SerializableImageAttachment(string url)
		{
			ArgumentNullException.ThrowIfNull(url);
			Url = url;
		}

		/// <summary>
		/// Creates a new instance of the <see cref="SerializableImageAttachment"/> class.
		/// </summary>
		/// <param name="format">The image format (e.g., "png", "jpg").</param>
		/// <param name="base64">The Base64-encoded image data.</param>
		/// <exception cref="ArgumentNullException">Thrown if the format or base64 parameters are null.</exception>
		public SerializableImageAttachment(string format, string base64)
		{
			ArgumentNullException.ThrowIfNull(format);
			ArgumentNullException.ThrowIfNull(base64);
			Url = "data:image/" + format + ";base64," + base64;
		}

		/// <summary>
		/// Creates a new instance of <see cref="SerializableImageAttachment"/> from an ImageSharp <see cref="Image"/>,
		/// encoded in <paramref name="format"/> and stored as a Base64 data URL.
		/// </summary>
		/// <param name="image">The ImageSharp <see cref="Image"/> to create the attachment from.</param>
		/// <param name="format">The format to encode the image in.</param>
		/// <param name="quality">The lossy quality for <see cref="ImageFormat.JPEG"/> and <see cref="ImageFormat.WebP"/>; ignored by the lossless formats.</param>
		public SerializableImageAttachment(Image image, ImageFormat format = ImageFormat.PNG, int quality = 90)
		{
			using var memstream = new MemoryStream();

			switch (format)
			{
				default:
				case ImageFormat.PNG:
					image.SaveAsPng(memstream);
					Url = "data:image/png;base64," + Convert.ToBase64String(memstream.ToArray());
					break;

				case ImageFormat.JPEG:
					image.SaveAsJpeg(memstream, new JpegEncoder { Quality = quality });
					Url = "data:image/jpeg;base64," + Convert.ToBase64String(memstream.ToArray());
					break;

				case ImageFormat.WebP:
					image.SaveAsWebp(memstream, new WebpEncoder { Quality = quality });
					Url = "data:image/webp;base64," + Convert.ToBase64String(memstream.ToArray());
					break;

				case ImageFormat.GIF:
					image.SaveAsGif(memstream);
					Url = "data:image/gif;base64," + Convert.ToBase64String(memstream.ToArray());
					break;
			}
		}

		/// <summary>
		/// Creates a new instance of <see cref="SerializableImageAttachment"/> from a file.
		/// </summary>
		/// <param name="path">The path to the image file.</param>
		/// <param name="format">The format to re-encode the image in.</param>
		/// <param name="quality">The lossy quality for <see cref="ImageFormat.JPEG"/> and <see cref="ImageFormat.WebP"/>; ignored by the lossless formats.</param>
		public static SerializableImageAttachment FromFile(string path, ImageFormat format = ImageFormat.PNG, int quality = 90)
		{
			return new SerializableImageAttachment(Image.Load(path), format, quality);
		}
	}
}