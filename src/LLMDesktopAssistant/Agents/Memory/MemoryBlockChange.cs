using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents.Settings;

namespace LLMDesktopAssistant.Agents.Memory
{
	/// <summary>
	/// The per-memory-block change (override) object. A null property means the definition value is used.
	/// </summary>
	public class MemoryBlockChange : AddonChangeBase
	{
		private MemoryBlockAttachmentMode? _mode;
		/// <summary>
		/// Gets or sets the access mode override.
		/// </summary>
		public MemoryBlockAttachmentMode? Mode
		{
			get => _mode;
			set => SetProperty(ref _mode, value);
		}

		private string? _embeddingModel;
		/// <summary>
		/// Gets or sets the embedding model override.
		/// </summary>
		public string? EmbeddingModel
		{
			get => _embeddingModel;
			set => SetProperty(ref _embeddingModel, value);
		}
	}
}
