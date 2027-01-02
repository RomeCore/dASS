using LLMDesktopAssistant.Addons.MVVM;
using LLMDesktopAssistant.Addons.MVVM.Elements;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Services.Instances;
using Material.Icons;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// Builds the addon cards of the Lua script addon type ('scripts/lua').
	/// </summary>
	/// <remarks>
	/// The Lua scripts have no hidden mode: they are not injected into prompts, they are loaded into
	/// the Lua environment of the chat. The factory therefore replaces the default enabled/hidden
	/// editor of <see cref="AddonCardFactoryBase{TAddon, TChange}"/> with the enabled-only one and
	/// lets the group cards aggregate the enabled state only. Everything else (source, category and
	/// diagnostic chips, tags, path, file actions, parameter editor and metadata block) is produced
	/// by the base factory.
	/// <para/>
	/// On top of that the card reports the load state of the script in this chat: a live chip, a block that
	/// explains a failure and, on the group card, the counts of the children that failed or are blocked.
	/// </remarks>
	[Service(typeof(IAddonCardFactory<LuaScriptInfo, LuaScriptChange>))]
	public class LuaScriptAddonCardFactory : AddonCardFactoryBase<LuaScriptInfo, LuaScriptChange>
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="LuaScriptAddonCardFactory"/> class.
		/// </summary>
		public LuaScriptAddonCardFactory(IServiceProvider services)
			: base(services)
		{
		}

		/// <inheritdoc/>
		protected override VisualIconKind TypeIcon => MaterialIconKind.ScriptTextOutline;

		/// <inheritdoc/>
		protected override void AddHeaderChanges(AddonCardContext<LuaScriptInfo, LuaScriptChange> context, List<IAddonCardElement> elements)
		{
			elements.Add(new AddonCardEnabledChange<LuaScriptInfo, LuaScriptChange>(context) { Order = HeaderOrder });
		}

		/// <inheritdoc/>
		protected override void AddGroupHeaderChanges(AddonGroupCardContext<LuaScriptInfo, LuaScriptChange> context, List<IAddonCardElement> elements)
		{
			elements.Add(new AddonCardGroupEnabledChange(context.Children) { Order = HeaderOrder });
		}

		/// <inheritdoc/>
		protected override void AddGroupChips(AddonGroupCardContext<LuaScriptInfo, LuaScriptChange> context, List<IAddonCardElement> elements)
		{
			base.AddGroupChips(context, elements);

			if (context.Services?.GetService<LuaService>() is not { } lua)
				return;

			elements.Add(new LuaScriptGroupStatusChip(lua.Scripts, context.Addons, LuaScriptLoadState.Failed)
			{
				Order = ChipOrder + 1
			});
			elements.Add(new LuaScriptGroupStatusChip(lua.Scripts, context.Addons, LuaScriptLoadState.Blocked)
			{
				Order = ChipOrder + 2
			});
		}

		/// <inheritdoc/>
		protected override void AddTypeChips(AddonCardContext<LuaScriptInfo, LuaScriptChange> context, List<IAddonCardElement> elements, int order)
		{
			var addon = context.Addon;

			if (addon.IsNative)
			{
				elements.Add(new AddonCardChip
				{
					Order = order++,
					Icon = MaterialIconKind.Cog,
					Label = Locale.GetKey("card.scripts.native")
				});
			}

			if (addon.Namespace is not null)
			{
				elements.Add(new AddonCardChip
				{
					Order = order,
					Icon = MaterialIconKind.CodeBraces,
					Label = addon.Namespace.Length == 0
						? Locale.GetKey("card.scripts.namespace.global")
						: Locale.GetConstKey(addon.Namespace),
					ToolTip = Locale.GetKey("card.scripts.namespace")
				});
			}

			if (context.Services.GetService<LuaService>() is { } lua)
			{
				elements.Add(new LuaScriptStatusChip(lua.Scripts, addon.Key, addon.IsNative)
				{
					Order = order + 10
				});
			}
		}

		/// <inheritdoc/>
		protected override void AddBlocks(AddonCardContext<LuaScriptInfo, LuaScriptChange> context, List<IAddonCardElement> elements)
		{
			AddParametersBlock(context, elements);

			var addon = context.Addon;
			ImmutableList<LocaleKeyBase> dependencies =
			[
				.. addon.Dependencies.Select(entry => Locale.GetConstKey(entry.ToString())),
				.. addon.OptionalDependencies.Select(entry =>
					Locale.GetFormattedKey("card.scripts.dependencies.optional", entry.ToString()))
			];
					
			AddChipsBlock(elements, Locale.GetKey("card.scripts.dependencies"), MaterialIconKind.LinkVariant,
				dependencies, BlockOrder + 5);

			AddTextBlock(elements, Locale.GetKey("card.scripts.manuals"), addon.Manuals, BlockOrder + 10);

			if (context.Services.GetService<LuaService>() is { } lua)
			{
				elements.Add(new LuaScriptStatusBlock(lua.Scripts, addon.Key, addon.IsNative)
				{
					Order = BlockOrder + 20
				});
			}

			AddMetadataBlock(context, elements, order: BlockOrder + 30);
		}
	}
}
