using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents.Settings;

namespace LLMDesktopAssistant.Agents.Memory
{
	/// <summary>
	/// The memory block addon (<c>memory/&lt;name&gt;/BLOCK.md</c>): a document defining the block's
	/// storage flags, default access mode and the contract of how to use it.
	/// The block data lives in the <c>data</c> folder inside the addon home directory.
	/// </summary>
	public class MemoryBlockInfo : AddonChangedBase<MemoryBlockInfo, MemoryBlockChange>
	{
		/// <summary>
		/// Gets or sets the default access mode of the block.
		/// </summary>
		public MemoryBlockAttachmentMode Mode
		{
			get;
			set => SetProperty(ref field, value);
		} = MemoryBlockAttachmentMode.Standard;

		/// <summary>
		/// Gets or sets the embedding model of the block, or <see langword="null"/> to use the effective chat selection.
		/// </summary>
		public string? EmbeddingModel
		{
			get;
			set => SetProperty(ref field, value);
		} = null;

		/// <summary>
		/// Gets or sets a value indicating whether facts are enabled for this memory block.
		/// </summary>
		public bool FactsEnabled
		{
			get;
			set => SetProperty(ref field, value);
		} = true;

		/// <summary>
		/// Gets or sets a value indicating whether logs are enabled for this memory block.
		/// </summary>
		public bool LogsEnabled
		{
			get;
			set => SetProperty(ref field, value);
		} = false;

		/// <summary>
		/// Gets the directory that stores the block database, next to the addon file.
		/// </summary>
		public string DataDirectory => System.IO.Path.Combine(HomeDirectory ?? string.Empty, "data");

		/// <summary>
		/// Determines whether the block allows reading.
		/// </summary>
		public bool AllowsReading() => Mode is MemoryBlockAttachmentMode.Standard or MemoryBlockAttachmentMode.ReadOnly;

		/// <summary>
		/// Determines whether the block allows writing.
		/// </summary>
		public bool AllowsWriting() => Mode is MemoryBlockAttachmentMode.Standard or MemoryBlockAttachmentMode.WriteOnly;
	}
}
