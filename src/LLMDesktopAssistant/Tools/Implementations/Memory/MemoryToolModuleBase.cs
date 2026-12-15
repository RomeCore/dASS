using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents.Memory;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Services.Agents;
using LLMDesktopAssistant.Tools.Execution.Contexts;
using LLMDesktopAssistant.Tools.Execution.Domain;

namespace LLMDesktopAssistant.Tools.Implementations.Memory
{
	/// <summary>
	/// The result of memory block resolution. Contains the resolved blocks and the reasons
	/// why the requested blocks were excluded, so tools can report meaningful errors.
	/// </summary>
	public sealed class MemoryBlockResolution
	{
		private readonly IReadOnlyList<MemoryBlockInfo> _blocks;
		private readonly IReadOnlyDictionary<string, string> _excluded;

		/// <summary>
		/// Initializes a new instance of the <see cref="MemoryBlockResolution"/> class.
		/// </summary>
		/// <param name="blocks">The resolved memory blocks.</param>
		/// <param name="excluded">The requested blocks that were excluded, mapped to the exclusion reason.</param>
		public MemoryBlockResolution(IReadOnlyList<MemoryBlockInfo> blocks, IReadOnlyDictionary<string, string> excluded)
		{
			_blocks = blocks;
			_excluded = excluded;
		}

		/// <summary>
		/// Gets the resolved memory blocks.
		/// </summary>
		public IReadOnlyList<MemoryBlockInfo> Blocks => _blocks;

		/// <summary>
		/// Gets the requested blocks that were excluded, mapped to the exclusion reason.
		/// </summary>
		public IReadOnlyDictionary<string, string> Excluded => _excluded;

		/// <summary>
		/// Gets a value indicating whether at least one memory block was resolved.
		/// </summary>
		public bool HasBlocks => _blocks.Count > 0;

		/// <summary>
		/// Builds an error message from the given generic message and the exclusion reasons.
		/// </summary>
		/// <param name="noBlocksMessage">The generic message used when no blocks were resolved.</param>
		/// <returns>The combined error message.</returns>
		public string BuildError(string noBlocksMessage)
		{
			if (_excluded.Count == 0)
				return noBlocksMessage;

			return string.Join(" ", _excluded.Values.Prepend(noBlocksMessage));
		}
	}

	/// <summary>
	/// Base class for memory-related tool modules. Provides access to the memory blocks of the
	/// sender agent and hides all memory tools when memory is disabled in the chat settings.
	/// </summary>
	public abstract class MemoryToolModuleBase : ToolModule
	{
		private readonly Chat _chat;
		private readonly IChatSettingsService _chatSettings;
		private readonly IAgentManagementService _agentManager;
		private readonly IAddonSetCollector<MemoryBlockInfo> _memoryBlockCollector;

		/// <summary>
		/// Gets the chat instance where the tools are executed.
		/// </summary>
		protected Chat Chat => _chat;

		/// <summary>
		/// Gets the agent management service used to resolve agent memory blocks.
		/// </summary>
		protected IAgentManagementService AgentManager => _agentManager;

		/// <summary>
		/// Initializes a new instance of the <see cref="MemoryToolModuleBase"/> class.
		/// </summary>
		protected MemoryToolModuleBase(Chat chat, IChatSettingsService chatSettings, IAgentManagementService agentManager,
			IAddonSetCollector<MemoryBlockInfo> memoryBlockCollector)
		{
			_chat = chat;
			_chatSettings = chatSettings;
			_agentManager = agentManager;
			_memoryBlockCollector = memoryBlockCollector;
		}

		/// <inheritdoc/>
		public override IEnumerable<ToolInfo> GetTools()
		{
			var memoryOpts = _chatSettings.Settings.Memory.GetEffectiveMemoryOptions();
			if (memoryOpts.EnableMemory && memoryOpts.ManualControlEnabled)
				return base.GetTools();
			return [];
		}

		/// <summary>
		/// Resolves a single memory block attached to the sender agent by its name,
		/// checking the specified access and content requirements.
		/// </summary>
		protected (MemoryBlockInfo? Block, string? Error) GetBlock(IToolExecutionContext ctx, string name,
			bool requireReading, bool requireWriting, bool requireFacts = false, bool requireLogs = false)
		{
			var resolution = GetBlocks(ctx, [name], requireReading, requireWriting, requireFacts, requireLogs);
			if (resolution.HasBlocks)
				return (resolution.Blocks[0], null);

			return (null, resolution.BuildError($"Memory block '{name}' is not available."));
		}

		/// <summary>
		/// Resolves the memory blocks attached to the sender agent of the specified context,
		/// optionally filtered by names and access requirements. Blocks that are excluded
		/// are reported together with the exclusion reason.
		/// </summary>
		protected MemoryBlockResolution GetBlocks(IToolExecutionContext ctx, string[]? names,
			bool requireReading, bool requireWriting, bool requireFacts = false, bool requireLogs = false)
		{
			// A script invocation has no owning message, so no sender agent can be resolved.
			var agent = ctx is ChatToolExecutionContext chatContext
				? _agentManager.TryGetSenderAgentDescriptor(chatContext.Message)
				: null;
			if (agent is null)
				return new MemoryBlockResolution([], new Dictionary<string, string>());

			var enabledBlocks = _memoryBlockCollector.GetAddonsForAgent(agent);
			var enabledByName = enabledBlocks.ToDictionary(b => b.Name, StringComparer.Ordinal);
			var available = _memoryBlockCollector.GetAvailableAddons();

			var blocks = new List<MemoryBlockInfo>();
			var excluded = new Dictionary<string, string>();
			var requested = names?.ToHashSet();

			foreach (var block in enabledBlocks)
			{
				if (requested is not null && !requested.Contains(block.Name))
					continue;

				if (!block.FactsEnabled && !block.LogsEnabled)
				{
					excluded[block.Name] = $"Memory block '{block.Name}' has both facts and logs disabled.";
					continue;
				}
				if (requireReading && !block.AllowsReading())
				{
					excluded[block.Name] = $"Memory block '{block.Name}' does not allow reading.";
					continue;
				}
				if (requireWriting && !block.AllowsWriting())
				{
					excluded[block.Name] = $"Memory block '{block.Name}' does not allow writing.";
					continue;
				}
				if (requireFacts && !block.FactsEnabled)
				{
					excluded[block.Name] = $"Memory block '{block.Name}' has facts disabled.";
					continue;
				}
				if (requireLogs && !block.LogsEnabled)
				{
					excluded[block.Name] = $"Memory block '{block.Name}' has logs disabled.";
					continue;
				}

				blocks.Add(block);
			}

			if (requested is not null)
			{
				foreach (var name in requested)
				{
					if (enabledByName.ContainsKey(name))
						continue;

					excluded[name] = available.GetByName(name) is not null
						? $"Memory block '{name}' is disabled in the agent settings."
						: $"Memory block '{name}' is not attached to the agent.";
				}
			}

			return new MemoryBlockResolution(blocks, excluded);
		}
	}
}
