using System.Diagnostics;
using System.Text;
using Avalonia.Controls;
using Avalonia.Layout;
using CommunityToolkit.Mvvm.Input;
using LLMDesktopAssistant.Addons.MVVM.Elements;
using LLMDesktopAssistant.Addons.Removal;
using LLMDesktopAssistant.Controls.Dialogs;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Prompting;
using LLMDesktopAssistant.Prompting.Footprints;
using LLMDesktopAssistant.Services.Instances;
using Material.Icons;

namespace LLMDesktopAssistant.Addons.MVVM
{
	/// <summary>
	/// The base of every addon card factory. Builds all elements that do not depend on the concrete addon
	/// type: the enable/hide override editors, the source, category and diagnostic chips, the tag chips,
	/// the path label and the file actions. The type-specific elements are added by the derived factory
	/// through the <c>Add*</c> hooks, which are called in a fixed order.
	/// </summary>
	/// <typeparam name="TAddon">The type of the addon the factory builds cards for.</typeparam>
	/// <typeparam name="TChange">The type of the change (override) object of that addon.</typeparam>
	public abstract class AddonCardFactoryBase<TAddon, TChange> : IAddonCardFactory<TAddon, TChange>
		where TAddon : AddonChangedBase<TAddon, TChange>
		where TChange : AddonChangeBase, new()
	{
		/// <summary>The order of the override editors shown in the card header.</summary>
		protected const int HeaderOrder = 0;

		/// <summary>The order of the chips.</summary>
		protected const int ChipOrder = 100;

		/// <summary>The order of the type-specific chips: the band between the common chips and the tags.</summary>
		protected const int TypeChipOrder = 200;

		/// <summary>The order of the tag chips.</summary>
		protected const int TagOrder = 300;

		/// <summary>The order of the blocks.</summary>
		protected const int BlockOrder = 300;

		/// <summary>The order of the elements shown at the left side of the action row.</summary>
		protected const int ActionRowOrder = 400;

		/// <summary>The order of the action buttons.</summary>
		protected const int ActionOrder = 500;

		/// <summary>
		/// Gets the icon shown in the header of the cards of the addon type.
		/// </summary>
		protected abstract VisualIconKind TypeIcon { get; }

		private readonly IExplorerOpener? _explorerOpener;
		private readonly IToastService? _toastService;
		private readonly IAddonRemovalService? _removalService;

		/// <summary>
		/// Initializes a new instance of the <see cref="AddonCardFactoryBase{TAddon, TChange}"/> class.
		/// </summary>
		protected AddonCardFactoryBase(IServiceProvider services)
		{
			_explorerOpener = services.GetService<IExplorerOpener>();
			_toastService = services.GetService<IToastService>();
			_removalService = services.GetService<IAddonRemovalService>();
		}

		/// <inheritdoc/>
		public AddonCardViewModel Create(AddonCardContext<TAddon, TChange> context)
		{
			ArgumentNullException.ThrowIfNull(context);

			var elements = new List<IAddonCardElement>();

			AddHeaderChanges(context, elements);
			AddHeaderElements(context, elements);
			AddChips(context, elements);
			AddTags(context, elements);
			AddBlocks(context, elements);
			AddDiagnosticBlock(context, elements);
			AddActionRowElements(context, elements);
			AddActions(context, elements);
			AddTypeActions(context, elements, ActionOrder + 100);

			// Every chip is told which group the card sits in, so a chip naming the same value as the group card
			// hides itself. No chip declares it: the comparison is between the label and the title.
			foreach (var chip in elements.OfType<AddonCardChip>())
				chip.GroupTitle = context.GroupTitle;

			var (namePrefix, namePrefixKind) = GetNamePrefix(context);

			return new AddonCardViewModel(elements)
			{
				Icon = context.Addon.Icon ?? TypeIcon,
				Name = context.Addon.NameKey,
				NamePrefix = namePrefix,
				NamePrefixKind = namePrefixKind,
				Subtitle = GetSubtitle(context),
				Description = context.Addon.DescriptionKey,
				ResetCommand = new RelayCommand(context.Reset)
			};
		}

		/// <inheritdoc/>
		public AddonCardViewModel CreateGroup(AddonGroupCardContext<TAddon, TChange> context)
		{
			ArgumentNullException.ThrowIfNull(context);

			var elements = new List<IAddonCardElement>();

			AddGroupHeaderChanges(context, elements);
			AddGroupChips(context, elements);
			AddGroupBlocks(context, elements);

			var card = new AddonCardViewModel(elements)
			{
				Icon = context.Key.Icon ?? TypeIcon,
				Name = context.Key.Title,
				Description = context.Key.Description,
				ResetCommand = new RelayCommand(() => ResetVisibleChildren(context.Children))
			};

			// The children are copied into the mutable collection of the card, which the list reorders later.
			card.Children.Reset(context.Children);

			return card;
		}

		/// <summary>
		/// Adds the aggregate change elements of the group card. Only header change elements are
		/// aggregated: by default the group gets the aggregate enabled/hidden toggles, while the
		/// type-specific aggregates (an approval level selector of the tools, a model selector of the
		/// sub-agents) are added by the derived factories.
		/// </summary>
		protected virtual void AddGroupHeaderChanges(AddonGroupCardContext<TAddon, TChange> context, List<IAddonCardElement> elements)
		{
			elements.Add(new AddonCardGroupEnabledHiddenChange(context.Children) { Order = HeaderOrder });
		}

		/// <summary>
		/// Adds the chips of the group card: by default the live count of the children.
		/// </summary>
		protected virtual void AddGroupChips(AddonGroupCardContext<TAddon, TChange> context, List<IAddonCardElement> elements)
		{
			elements.Add(new AddonCardGroupCountChip(context.Children) { Order = ChipOrder });
		}

		/// <summary>
		/// Adds the blocks of the group card. By default the summed footprint of the children, and only when the
		/// children have footprints to sum: an addon kind that is never announced in the prompt gets no number.
		/// </summary>
		/// <remarks>
		/// A chat-level page has no prompt mode, hence no current rung, so a group there shows no number at all -
		/// a partial sum would read as a complete one.
		/// </remarks>
		protected virtual void AddGroupBlocks(AddonGroupCardContext<TAddon, TChange> context, List<IAddonCardElement> elements)
		{
			if (context.Agent is null)
				return;

			var hasFootprints = context.Children
				.SelectMany(child => child.Elements)
				.Any(element => element is AddonFootprintBlock<TAddon, TChange>);

			if (!hasFootprints)
				return;

			elements.Add(new AddonGroupFootprintBlock<TAddon, TChange>(context.Children)
			{
				Order = BlockOrder,
				Title = Locale.GetKey("card.footprint.title")
			});
		}

		/// <summary>
		/// Resets all overrides of the visible children of the group.
		/// </summary>
		private static void ResetVisibleChildren(ImmutableList<AddonCardViewModel> children)
		{
			foreach (var child in children)
			{
				if (child.IsVisible && child.HasChanges)
					child.ResetCommand?.Execute(null);
			}
		}

		// =====================================================
		// === Header                                        ===
		// =====================================================

		/// <summary>
		/// Adds the "enabled" and "hidden" override editors of every addon.
		/// </summary>
		protected virtual void AddHeaderChanges(AddonCardContext<TAddon, TChange> context, List<IAddonCardElement> elements)
		{
			elements.Add(new AddonCardEnabledHiddenChange<TAddon, TChange>(context) { Order = HeaderOrder });
		}

		/// <summary>
		/// Hook: adds the type-specific override editors (selectors, model pickers, ...) to the card header.
		/// </summary>
		protected virtual void AddHeaderElements(AddonCardContext<TAddon, TChange> context, List<IAddonCardElement> elements)
		{
		}

		/// <summary>
		/// Gets the name prefix of the card and the theme role it is painted with. By default the card has no
		/// prefix; the addon source is shown by the source chip instead.
		/// </summary>
		protected virtual (LocaleKeyBase? Prefix, AddonCardNamePrefixKind Kind) GetNamePrefix(
			AddonCardContext<TAddon, TChange> context)
		{
			return (null, AddonCardNamePrefixKind.Default);
		}

		/// <summary>
		/// Gets the subtitle of the card: the addon identifier, but only when the display name of the addon
		/// differs from it. Returns <see langword="null"/> in every other case.
		/// </summary>
		protected virtual LocaleKeyBase? GetSubtitle(AddonCardContext<TAddon, TChange> context)
		{
			if (string.Equals(context.Addon.NameKey.Value, context.Addon.Name, StringComparison.Ordinal))
				return null;

			return Locale.GetConstKey(context.Addon.Name);
		}

		// =====================================================
		// === Chips                                         ===
		// =====================================================

		/// <summary>
		/// Adds the chips of the card: the source chip, the category chip, the diagnostic chips and the
		/// type-specific chips of the derived factory.
		/// </summary>
		protected virtual void AddChips(AddonCardContext<TAddon, TChange> context, List<IAddonCardElement> elements)
		{
			AddSourceChip(context, elements, ChipOrder);
			AddCategoryChip(context, elements, ChipOrder + 1);
			AddDiagnosticChips(context, elements, ChipOrder + 10);
			AddTypeChips(context, elements, TypeChipOrder);
		}

		/// <summary>
		/// Adds the chip that shows where the addon comes from. It is drawn without a border and dimmed,
		/// so that it does not compete with the meaningful chips. An addon of unknown origin gets no chip:
		/// the chip would only say that the card does not know.
		/// </summary>
		protected virtual void AddSourceChip(AddonCardContext<TAddon, TChange> context, List<IAddonCardElement> elements, int order)
		{
			if (context.Addon.AddonSource is AddonSource.Unknown)
				return;

			elements.Add(new AddonCardChip
			{
				Order = order,
				HasBorder = false,
				Opacity = 0.5,
				Icon = GetSourceIcon(context.Addon),
				Label = GetSourceLabel(context.Addon)
			});
		}

		/// <summary>
		/// Adds the chip that shows the category declared by the addon, if any.
		/// </summary>
		protected virtual void AddCategoryChip(AddonCardContext<TAddon, TChange> context, List<IAddonCardElement> elements, int order)
		{
			if (context.Addon.CategoryKey is not { } category)
				return;

			elements.Add(new AddonCardChip
			{
				Order = order,
				Icon = context.Addon.CategoryIcon ?? MaterialIconKind.FolderOutline,
				Label = category,
				ToolTip = Locale.GetKey("card.category")
			});
		}

		/// <summary>
		/// Adds one chip per diagnostic flag of the addon. The chip carries the severity color and the
		/// hint of the flag, so an addon with parsing problems is understandable right from the list.
		/// </summary>
		protected virtual void AddDiagnosticChips(AddonCardContext<TAddon, TChange> context, List<IAddonCardElement> elements, int order)
		{
			foreach (var flag in AddonDiagnosticFlagInfo.CreateFromDiagnostic(context.Addon.Diagnostic))
			{
				elements.Add(new AddonCardSeverityChip
				{
					Order = order++,
					Severity = flag.Severity,
					Icon = flag.Icon,
					Label = flag.DisplayName,
					ToolTip = flag.Description
				});
			}
		}

		/// <summary>
		/// Hook: adds the chips that describe the type-specific data of the addon (tool counts, linked
		/// skills, memory blocks, ...).
		/// </summary>
		protected virtual void AddTypeChips(AddonCardContext<TAddon, TChange> context, List<IAddonCardElement> elements, int order)
		{
		}

		// =====================================================
		// === Tags                                          ===
		// =====================================================

		/// <summary>
		/// Adds one chip per tag of the addon. When the host provides a tag command, the chips are
		/// clickable and let the user filter the list by the clicked tag.
		/// </summary>
		protected virtual void AddTags(AddonCardContext<TAddon, TChange> context, List<IAddonCardElement> elements)
		{
			var order = TagOrder;
			var command = context.TagClickCommand;

			foreach (var tag in context.Addon.Tags.Order(StringComparer.OrdinalIgnoreCase))
			{
				elements.Add(command is null
					? new AddonCardChip
					{
						Order = order++,
						Icon = MaterialIconKind.Tag,
						Label = Locale.GetConstKey(tag)
					}
					: new AddonCardTagChip
					{
						Order = order++,
						Icon = MaterialIconKind.Tag,
						Label = Locale.GetConstKey(tag),
						ToolTip = Locale.GetKey("card.tag.filter"),
						Command = command,
						CommandParameter = tag
					});
			}
		}

		// =====================================================
		// === Blocks                                        ===
		// =====================================================

		/// <summary>
		/// Hook: adds the blocks of the card using the <c>Add*Block</c> helpers of this class.
		/// </summary>
		protected virtual void AddBlocks(AddonCardContext<TAddon, TChange> context, List<IAddonCardElement> elements)
		{
		}

		/// <summary>
		/// Adds the footprint strip of the card: the cost of the addon at each rung of its ladder.
		/// </summary>
		/// <param name="context">The card context.</param>
		/// <param name="elements">The element list to add the block to. The visibility element has to be there already.</param>
		/// <param name="ladder">Produces the ladder of the addon, recomputed on every refresh.</param>
		/// <param name="visibleRung">The rung a visible addon of the kind pays for, read live: a skill's depends on its injection mode.</param>
		/// <param name="order">The order of the block.</param>
		/// <remarks>
		/// The current rung is resolved through the visibility element of the card, so the strip and the selector next to
		/// it cannot disagree. A disabled addon resolves to nothing at all - it is absent from the prompt whatever its
		/// visibility says, and the enabled toggle is right there - and a chat-level page has no prompt mode to resolve
		/// an adaptive addon with, so it highlights no rung either.
		/// </remarks>
		protected void AddFootprintBlock(AddonCardContext<TAddon, TChange> context, List<IAddonCardElement> elements,
			Func<ImmutableList<AddonFootprintEntry>> ladder, Func<AddonPromptRung> visibleRung, int order = BlockOrder)
		{
			var state = elements.OfType<IAddonCardEnabledHiddenChange>().FirstOrDefault();

			var footprint = new AddonFootprintViewModel(ladder, entries =>
			{
				if (context.Agent is not { } agent || state is null)
					return null;

				if (!state.IsEnabled)
					return AddonPromptRung.Hidden;

				return AddonFootprintService.CurrentRung(
					AddonPromptVisibility.For(state.EffectiveVisibility, agent.Context.PromptMode), visibleRung());
			});

			elements.Add(new AddonFootprintBlock<TAddon, TChange>(context, footprint, state)
			{
				Order = order,
				Title = Locale.GetKey("card.footprint.title")
			});
		}

		/// <summary>
		/// Adds a collapsible block that edits the parameters declared by the parameter schema of the addon.
		/// Does nothing when the addon has no parameter schema.
		/// </summary>
		/// <param name="context">The card context.</param>
		/// <param name="elements">The element list to add the block to.</param>
		/// <param name="title">The title of the block, or <see langword="null"/> for the generic one.</param>
		/// <param name="order">The order of the block.</param>
		protected static void AddParametersBlock(AddonCardContext<TAddon, TChange> context, List<IAddonCardElement> elements,
			LocaleKeyBase? title = null, int order = BlockOrder)
		{
			if (context.Addon.ParameterSchema is null)
				return;

			elements.Add(new AddonCardParametersBlock<TAddon, TChange>(context)
			{
				Order = order,
				Title = title ?? Locale.GetKey("card.parameters")
			});
		}

		/// <summary>
		/// Adds a details block that shows a text, for example the body of the addon file.
		/// Does nothing when the text is empty.
		/// </summary>
		protected static void AddTextBlock(List<IAddonCardElement> elements, LocaleKeyBase title, string? text,
			int order = BlockOrder + 10)
		{
			if (string.IsNullOrWhiteSpace(text))
				return;

			elements.Add(new AddonCardBlock
			{
				Order = order,
				Title = title,
				Visibility = AddonCardBlockVisibility.Details,
				Content = new AddonCardBodyTextViewModel(text.Trim())
			});
		}

		/// <summary>
		/// Adds a details block with one chip per label. Does nothing when there are no labels.
		/// </summary>
		protected static void AddChipsBlock(List<IAddonCardElement> elements, LocaleKeyBase title, VisualIconKind? icon,
			IEnumerable<LocaleKeyBase> labels, int order = BlockOrder + 20, AddonCardBlockVisibility visibility = AddonCardBlockVisibility.Details)
		{
			ImmutableList<IAddonCardChip>.Builder chips = ImmutableList.CreateBuilder<IAddonCardChip>();

			foreach (var label in labels)
				chips.Add(new AddonCardChip
				{
					Icon = icon,
					Label = label
				});

			if (chips.Count == 0)
				return;

			elements.Add(new AddonCardBlock
			{
				Order = order,
				Title = title,
				Visibility = visibility,
				Chips = chips.ToImmutable()
			});
		}

		/// <summary>
		/// Adds the details block that spells out the free-form diagnostic of the addon: the messages and the
		/// exception texts, which do not fit into a chip. Does nothing when the diagnostic carries neither.
		/// </summary>
		protected virtual void AddDiagnosticBlock(AddonCardContext<TAddon, TChange> context, List<IAddonCardElement> elements)
		{
			var diagnostic = context.Addon.Diagnostic;

			if (diagnostic is null)
				return;

			var builder = new StringBuilder();

			foreach (var message in diagnostic.Messages)
			{
				if (string.IsNullOrWhiteSpace(message))
					continue;

				builder.AppendLine(message.Trim());
			}

			foreach (var exception in diagnostic.Exceptions)
			{
				builder.AppendLine($"{exception.GetType().Name}: {exception.Message}");

				if (!string.IsNullOrWhiteSpace(exception.StackTrace))
					builder.AppendLine(exception.StackTrace);
			}

			AddTextBlock(elements, Locale.GetKey("card.diagnostic"), builder.ToString(), BlockOrder + 40);
		}

		/// <summary>
		/// Adds a details block with the metadata declared by the addon (both the known and the additional
		/// fields). Does nothing when the addon has no metadata.
		/// </summary>
		protected static void AddMetadataBlock(AddonCardContext<TAddon, TChange> context, List<IAddonCardElement> elements,
			LocaleKeyBase? title = null, int order = BlockOrder + 30)
		{
			ImmutableList<IAddonCardChip>.Builder chips = ImmutableList.CreateBuilder<IAddonCardChip>();

			foreach (var (type, value) in context.Addon.Metadata)
			{
				if (string.IsNullOrWhiteSpace(value))
					continue;

				// The value is data and stays a constant; the label of the field is a key, so it keeps following
				// a language change and rides on the tooltip instead of eating half of the chip.
				chips.Add(new AddonCardChip
				{
					Icon = GetMetadataIcon(type),
					Label = Locale.GetConstKey(value),
					ToolTip = Locale.GetKey($"card.metadata.{type.ToString().ToLowerInvariant()}")
				});
			}

			foreach (var (key, value) in context.Addon.AdditionalMetadata)
			{
				if (string.IsNullOrWhiteSpace(key))
					continue;

				chips.Add(new AddonCardChip
				{
					Icon = MaterialIconKind.CardText,
					Label = Locale.GetConstKey(string.IsNullOrWhiteSpace(value) ? key : $"{key}: {value}")
				});
			}

			if (chips.Count == 0)
				return;

			elements.Add(new AddonCardBlock
			{
				Order = order,
				Title = title ?? Locale.GetKey("card.metadata"),
				Visibility = AddonCardBlockVisibility.Details,
				Chips = chips.ToImmutable()
			});
		}

		// =====================================================
		// === Action row                                    ===
		// =====================================================

		/// <summary>
		/// Adds the path of the addon file to the left side of the action row, if the addon is file-based.
		/// </summary>
		protected virtual void AddActionRowElements(AddonCardContext<TAddon, TChange> context, List<IAddonCardElement> elements)
		{
			if (string.IsNullOrEmpty(context.Addon.Path))
				return;

			elements.Add(new AddonCardActionRowElement
			{
				Order = ActionRowOrder,
				Content = new AddonCardPathViewModel(context.Addon.Path)
			});
		}

		/// <summary>
		/// Adds the file actions of the addon: open the file, reveal it in the file explorer and delete it.
		/// Does nothing for addons that are not backed by an existing file.
		/// </summary>
		protected virtual void AddActions(AddonCardContext<TAddon, TChange> context, List<IAddonCardElement> elements)
		{
			var path = context.Addon.Path;

			if (string.IsNullOrEmpty(path) || !File.Exists(path))
				return;

			var order = ActionOrder;

			elements.Add(new AddonCardAction
			{
				Order = order++,
				Icon = MaterialIconKind.Pencil,
				ToolTip = OpenFileToolTip,
				Command = new RelayCommand(() => OpenFile(path))
			});

			elements.Add(new AddonCardAction
			{
				Order = order++,
				Icon = MaterialIconKind.FolderOpen,
				ToolTip = ShowInExplorerToolTip,
				Command = new RelayCommand(() => _explorerOpener?.ShowFileInExplorer(path))
			});

			if (_removalService?.CanRemove(context.Addon) is true)
			{
				elements.Add(new AddonCardAction
				{
					Order = order,
					Icon = MaterialIconKind.Delete,
					ToolTip = DeleteFileToolTip,
					Command = new AsyncRelayCommand(() => DeleteFileAsync(context))
				});
			}
		}

		/// <summary>
		/// Hook: adds the type-specific action buttons after the file actions.
		/// </summary>
		protected virtual void AddTypeActions(AddonCardContext<TAddon, TChange> context, List<IAddonCardElement> elements, int order)
		{
		}

		// =====================================================
		// === File actions                                  ===
		// =====================================================

		/// <summary>Gets the tooltip of the "open file" action.</summary>
		protected virtual LocaleKeyBase OpenFileToolTip => Locale.GetKey("card.actions.open");

		/// <summary>Gets the tooltip of the "show in explorer" action.</summary>
		protected virtual LocaleKeyBase ShowInExplorerToolTip => Locale.GetKey("card.actions.explorer");

		/// <summary>Gets the tooltip of the "delete file" action.</summary>
		protected virtual LocaleKeyBase DeleteFileToolTip => Locale.GetKey("card.actions.delete");

		/// <summary>Gets the title of the delete confirmation dialog.</summary>
		protected virtual LocaleKeyBase DeleteDialogTitle => Locale.GetKey("card.delete.title");

		/// <summary>Gets the description of the delete confirmation dialog for the given addon.</summary>
		protected virtual LocaleKeyBase GetDeleteDialogDescription(TAddon addon) =>
			Locale.GetFormattedKey("card.delete.confirm", addon.Path ?? addon.Name);

		private void OpenFile(string path)
		{
			try
			{
				Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
			}
			catch (Exception ex)
			{
				_toastService?.ShowError(Locale.Get("common.error"), ex.Message);
			}
		}

		private async Task DeleteFileAsync(AddonCardContext<TAddon, TChange> context, CancellationToken cancellationToken = default)
		{
			var addon = context.Addon;
			var path = addon.Path;

			if (string.IsNullOrEmpty(path) || !File.Exists(path))
				return;

			var confirm = new ConfirmDialogViewModel
			{
				Title = DeleteDialogTitle.Value,
				Description = GetDeleteDialogDescription(addon).Value,
				ConfirmText = Locale.Get("common.delete"),
				CancelText = Locale.Get("common.cancel"),
				IsDanger = true
			};

			var result = await DialogManager.ShowDialogAsync(confirm);
			if (result is not bool confirmed || !confirmed)
				return;

			if (_removalService is null)
				return;

			try
			{
				if (await _removalService.RemoveAsync(addon, cancellationToken))
					context.OnDeleted?.Invoke();
			}
			catch (Exception ex)
			{
				_toastService?.ShowError(Locale.Get("common.error"), ex.Message);
			}
		}

		// =====================================================
		// === Helpers                                       ===
		// =====================================================

		/// <summary>
		/// Gets the icon that represents the source the addon was loaded from.
		/// </summary>
		protected static VisualIconKind GetSourceIcon(TAddon addon) => addon.AddonSource switch
		{
			AddonSource.Pack => addon.SourcePack?.Source is AddonPackSource.AgentsHome or AddonPackSource.UserAgentsHome
				? MaterialIconKind.Folder
				: MaterialIconKind.PackageVariant,
			AddonSource.Template => MaterialIconKind.FileCode,
			_ => MaterialIconKind.HelpCircle
		};

		/// <summary>
		/// Gets the localized label of the source the addon was loaded from: the name of the pack where there is
		/// one, so a card of a pack says which pack it comes from instead of just saying that it has a pack.
		/// </summary>
		protected static LocaleKeyBase GetSourceLabel(TAddon addon) =>
			addon.AddonSource is AddonSource.Pack && addon.SourcePack is { } pack
				? pack.NameKey
				: Locale.GetKey($"card.source.{addon.AddonSource.ToString().ToLowerInvariant()}");

		private static VisualIconKind GetMetadataIcon(AddonMetadataType type) => type switch
		{
			AddonMetadataType.Author => MaterialIconKind.Account,
			AddonMetadataType.License => MaterialIconKind.CardText,
			AddonMetadataType.Version => MaterialIconKind.Tag,
			_ => MaterialIconKind.Information
		};

	}
}
