using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents.Memory;
using LLMDesktopAssistant.Agents.Settings;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.Services;

namespace LLMDesktopAssistant.Agents.Tasks
{
	/// <summary>
	/// An immutable snapshot of a memory block resolved for an agent task: it holds the effective
	/// block addon and captures read/write access at task launch time.
	/// </summary>
	public sealed class TaskMemoryBlock
	{
		/// <summary>
		/// Gets the memory block this snapshot points to.
		/// </summary>
		public required MemoryBlockInfo Block { get; init; }

		/// <summary>
		/// Gets a value indicating whether the task can read from the block.
		/// </summary>
		public required bool CanRead { get; init; }

		/// <summary>
		/// Gets a value indicating whether the task can write to the block.
		/// </summary>
		public required bool CanWrite { get; init; }

		/// <summary>
		/// Creates a snapshot from a memory block and a mode.
		/// </summary>
		public static TaskMemoryBlock FromBlock(MemoryBlockInfo block, MemoryBlockAttachmentMode mode, string? fallbackEmbeddingModel = null)
		{
			var resolved = block;
			if (string.IsNullOrWhiteSpace(block.EmbeddingModel) && !string.IsNullOrWhiteSpace(fallbackEmbeddingModel))
			{
				resolved = block.Clone();
				resolved.EmbeddingModel = fallbackEmbeddingModel;
			}

			return new TaskMemoryBlock
			{
				Block = resolved,
				CanRead = mode is MemoryBlockAttachmentMode.Standard or MemoryBlockAttachmentMode.ReadOnly,
				CanWrite = mode is MemoryBlockAttachmentMode.Standard or MemoryBlockAttachmentMode.WriteOnly
			};
		}

		/// <summary>
		/// Resolves the memory block snapshots available to the specified agent in the specified chat.
		/// Returns an empty list when memory is disabled for the chat or the agent.
		/// </summary>
		/// <param name="chat">The chat providing the memory settings.</param>
		/// <param name="agent">The agent whose memory blocks should be resolved.</param>
		/// <returns>The resolved immutable list of snapshots.</returns>
		public static ImmutableList<TaskMemoryBlock> ResolveBlocks(Chat chat, ChatAgentDescriptor? agent)
		{
			var memoryOptions = chat.Services.GetRequiredService<IChatSettingsService>().Settings.Memory.GetEffectiveMemoryOptions();
			if (!memoryOptions.EnableMemory || !memoryOptions.ManualControlEnabled || agent is null || !agent.Memory.EnableMemory)
				return [];

			var collector = chat.Services.GetRequiredService<IAddonSetCollector<MemoryBlockInfo>>();
			return collector.GetAddonsForAgent(agent)
				.Where(b => (b.FactsEnabled || b.LogsEnabled) && (b.AllowsReading() || b.AllowsWriting()))
				.Select(b => new TaskMemoryBlock
				{
					Block = b,
					CanRead = b.AllowsReading(),
					CanWrite = b.AllowsWriting()
				})
				.ToImmutableList();
		}
	}
}
