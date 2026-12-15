using CommunityToolkit.Mvvm.Input;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.MVVM;
using LLMDesktopAssistant.Addons.MVVM.Elements;
using LLMDesktopAssistant.Agents.Memory.MVVM;
using LLMDesktopAssistant.Agents.Settings;
using LLMDesktopAssistant.Controls.Dialogs;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Prompting.Footprints;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Services.Instances;
using Material.Icons;

namespace LLMDesktopAssistant.Agents.Memory
{
	/// <summary>
	/// Builds the addon cards of the memory block addon type ('memory').
	/// </summary>
	[Service(typeof(IAddonCardFactory<MemoryBlockInfo, MemoryBlockChange>))]
	public class MemoryBlockAddonCardFactory : AddonCardFactoryBase<MemoryBlockInfo, MemoryBlockChange>
	{
		private static readonly ImmutableList<AddonCardSelectorOption<MemoryBlockAttachmentMode?>> AccessModes =
			[.. Enum.GetValues<MemoryBlockAttachmentMode>()
				.Select(mode => new AddonCardSelectorOption<MemoryBlockAttachmentMode?>(
					mode,
					Locale.GetKey($"memory.attachment_mode.{mode.ToString().ToLowerInvariant()}")))];

		/// <summary>
		/// Initializes a new instance of the <see cref="MemoryBlockAddonCardFactory"/> class.
		/// </summary>
		public MemoryBlockAddonCardFactory(IServiceProvider services)
			: base(services)
		{
		}

		/// <inheritdoc/>
		protected override VisualIconKind TypeIcon => MaterialIconKind.Database;

		/// <inheritdoc/>
		protected override void AddBlocks(AddonCardContext<MemoryBlockInfo, MemoryBlockChange> context, List<IAddonCardElement> elements)
		{
			var addon = context.Addon;
			var footprint = context.Services.GetRequiredService<AddonFootprintService>();

			AddFootprintBlock(context, elements,
				() => footprint.ForMemoryBlock(addon, context.Change?.Mode ?? addon.Mode),
				() => AddonPromptRung.Description, order: BlockOrder - 10);

			elements.Add(new AddonCardSelectorBlock<MemoryBlockInfo, MemoryBlockChange, MemoryBlockAttachmentMode?>(
				context,
				AccessModes,
				getReference: a => a.Mode,
				getOverride: change => change.Mode,
				setOverride: (change, value) => change.Mode = value)
			{
				Order = BlockOrder + 10,
				Title = Locale.GetKey("card.memory.mode"),
				Visibility = AddonCardBlockVisibility.Inline
			});

			elements.Add(new AddonCardModelSelectorBlock<MemoryBlockInfo, MemoryBlockChange>(
				context,
				getDefinitionModel: a => a.EmbeddingModel,
				getModelOverride: change => change.EmbeddingModel,
				setModelOverride: (change, model) => change.EmbeddingModel = model)
			{
				Order = BlockOrder + 11,
				Title = Locale.GetKey("card.memory.embedding_model"),
				Visibility = AddonCardBlockVisibility.Inline
			});

			AddTextBlock(elements, Locale.GetKey("card.body"), addon.BodyGetter(addon), BlockOrder + 20);
			AddMetadataBlock(context, elements, order: BlockOrder + 30);
		}

		/// <inheritdoc/>
		protected override void AddTypeActions(AddonCardContext<MemoryBlockInfo, MemoryBlockChange> context, List<IAddonCardElement> elements, int order)
		{
			var addon = context.Addon;

			elements.Add(new AddonCardAction
			{
				Order = order++,
				Icon = MaterialIconKind.FormatListBulleted,
				ToolTip = Locale.GetKey("card.memory.facts"),
				Command = new AsyncRelayCommand(async () =>
				{
					var store = ServiceRegistry.Provider.GetRequiredService<IMemoryFactStore>();
					await DialogManager.ShowDialogAsync(new MemoryBlockFactsViewModel(addon, store));
				})
			});

			elements.Add(new AddonCardAction
			{
				Order = order,
				Icon = MaterialIconKind.History,
				ToolTip = Locale.GetKey("card.memory.logs"),
				Command = new AsyncRelayCommand(async () =>
				{
					var store = ServiceRegistry.Provider.GetRequiredService<IMemoryLogStore>();
					await DialogManager.ShowDialogAsync(new MemoryBlockLogsViewModel(addon, store));
				})
			});
		}
	}
}
