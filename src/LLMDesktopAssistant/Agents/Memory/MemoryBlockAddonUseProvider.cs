using LLMDesktopAssistant.Addons.Use;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Tools.Implementations.Addons;
using Material.Icons;

namespace LLMDesktopAssistant.Agents.Memory
{
	/// <summary>
	/// The <c>addon-use</c> provider for memory blocks: returns the block contract.
	/// </summary>
	[Service(typeof(IAddonUseProvider))]
	public class MemoryBlockAddonUseProvider : IAddonUseProvider
	{
		/// <inheritdoc/>
		public AddonKind Kind => AddonKind.MemoryBlock;

		/// <inheritdoc/>
		public IEnumerable<AddonUseCandidate> GetCandidates(AddonUseContext context)
		{
			if (context.IsTask)
			{
				return context.TaskMemoryBlocks
					.Where(b => b.CanRead || b.CanWrite)
					.Select(b => new AddonUseCandidate
					{
						Provider = this,
						Name = b.Block.Name,
						Aliases = b.Block.Aliases,
						Value = b.Block
					});
			}

			var services = context.ToolContext.Services;
			var chatSettings = services.GetService<IChatSettingsService>();
			if (chatSettings is null)
				return [];

			var options = chatSettings.Settings.Memory.GetEffectiveMemoryOptions();
			if (!options.EnableMemory || !options.ManualControlEnabled)
				return [];
			if (context.Agent is not null && !context.Agent.Memory.EnableMemory)
				return [];

			var collector = services.GetService<IAddonSetCollector<MemoryBlockInfo>>();
			if (collector is null)
				return [];

			var blocks = context.Agent is not null
				? collector.GetAddonsForAgent(context.Agent)
				: collector.GetAvailableAddons();
			return blocks
				.Where(b => (b.FactsEnabled || b.LogsEnabled) && (b.AllowsReading() || b.AllowsWriting()))
				.Select(block => new AddonUseCandidate
				{
					Provider = this,
					Name = block.Name,
					Aliases = block.Aliases,
					Value = block
				});
		}

		/// <inheritdoc/>
		public Task<AddonUseOutcome> UseAsync(AddonUseContext context, AddonUseCandidate candidate,
			CancellationToken cancellationToken = default)
		{
			if (candidate.Value is not MemoryBlockInfo block)
			{
				return Task.FromResult(new AddonUseOutcome
				{
					Success = false,
					Content = $"Unsupported memory block candidate: {candidate.Value.GetType().Name}.",
					UseMarkdown = true
				});
			}

			var body = block.BodyGetter(block);
			if (string.IsNullOrWhiteSpace(body))
			{
				body = string.IsNullOrWhiteSpace(block.Description)
					? $"Memory block '{block.Name}' has no contract."
					: block.Description;
			}

			return Task.FromResult(new AddonUseOutcome
			{
				Success = true,
				Content = AddonUseContent.Build(body, "memory block", block.HomeDirectory),
				Icon = MaterialIconKind.Database,
				StatusTitle = $"**{block.Name}**",
				UseMarkdown = true
			});
		}
	}
}
