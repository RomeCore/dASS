using System.Text.Json;

namespace LLMDesktopAssistant.Embeddings
{
	/// <summary>
	/// A record of an embedding database: the text behind the vector and the caller's payload.
	/// </summary>
	public sealed class SemanticEntry
	{
		/// <summary>
		/// The text the sector embeds; it is also the only input a rebuild can re-embed.
		/// </summary>
		public string Text { get; set; } = string.Empty;

		/// <summary>
		/// The caller's payload, stored as JSON next to the vector.
		/// </summary>
		/// <remarks>
		/// Serialization goes through
		/// <see cref="LLMDesktopAssistant.Scripting.Lua.Converters.LuaValueNodeConverterRegistry"/>:
		/// that is what lets Lua functions, images and other supported non-JSON values survive the
		/// round trip as marker strings.
		/// </remarks>
		public JsonElement? Metadata { get; set; }
	}
}
