using LLMDesktopAssistant.Addons.Removal;
using LLMDesktopAssistant.Services;

namespace LLMDesktopAssistant.Agents.Memory
{
	/// <summary>
	/// Releases the data of a memory block: the facts and the logs live in the block database next to the
	/// addon file, not in the file itself, so deleting the file alone would leave them behind.
	/// </summary>
	[Service(typeof(IAddonDataReleaser<MemoryBlockInfo>))]
	public class MemoryBlockDataReleaser(IMemoryDatabaseManager databases) : IAddonDataReleaser<MemoryBlockInfo>
	{
		/// <inheritdoc/>
		public async Task ReleaseAsync(MemoryBlockInfo addon, CancellationToken cancellationToken = default)
		{
			await databases.ClearAsync(addon, clearFacts: true, clearLogs: true, cancellationToken);
			await databases.ReleaseAsync(addon, cancellationToken);
		}
	}
}
