namespace LLMDesktopAssistant.Utils.Attachments
{
	/// <summary>
	/// The encoding an image attachment is stored in, namely the format named in its Base64 data URL.
	/// </summary>
	public enum ImageFormat
	{
		/// <summary>
		/// Lossless PNG.
		/// </summary>
		PNG,

		/// <summary>
		/// Lossy JPEG, sized by the quality argument.
		/// </summary>
		JPEG,

		/// <summary>
		/// Lossy WebP, sized by the quality argument.
		/// </summary>
		WebP,

		/// <summary>
		/// Lossless GIF, restricted to its 256-colour palette.
		/// </summary>
		GIF
	}
}