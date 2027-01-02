using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using LLMDesktopAssistant.Addons.MVVM;
using LLMDesktopAssistant.Addons.MVVM.Elements;
using LLMDesktopAssistant.LLM.MVVM.Settings;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Prompting.Footprints;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Services.Instances;
using LLMDesktopAssistant.Tools.MVVM.Elements;
using Material.Icons;

namespace LLMDesktopAssistant.Tools.MVVM
{
	/// <summary>
	/// Builds the addon cards of the tool addon type ('tools'): the enabled/hidden overrides of the header,
	/// the approval level selector, the policy mask and the specifier editor blocks. The group cards
	/// aggregate the approved level of their visible children with a "Mixed" selector.
	/// </summary>
	[Service(typeof(IAddonCardFactory<ToolInfo, ToolChange>))]
	public class ToolAddonCardFactory : AddonCardFactoryBase<ToolInfo, ToolChange>
	{
		private static readonly JsonSerializerOptions _argumentSchemaSerializationOptions = new()
		{
			Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
			TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
			WriteIndented = true
		};

		private static readonly ImmutableList<AddonCardSelectorOption<ToolApprovalLevel?>> _approvalOptions =
			[.. ToolApprovalLevelItem.All.Select(item =>
				new AddonCardSelectorOption<ToolApprovalLevel?>(item.Value, Locale.GetConstKey(item.DisplayName)))];

		/// <summary>
		/// Initializes a new instance of the <see cref="ToolAddonCardFactory"/> class.
		/// </summary>
		public ToolAddonCardFactory(IServiceProvider services)
			: base(services)
		{
		}

		/// <inheritdoc/>
		protected override VisualIconKind TypeIcon => MaterialIconKind.Wrench;

		/// <inheritdoc/>
		protected override (LocaleKeyBase? Prefix, AddonCardNamePrefixKind Kind) GetNamePrefix(
			AddonCardContext<ToolInfo, ToolChange> context) =>
			context.Addon.ToolSource switch
			{
				// A scriptable tool is the one the user edits here, so it takes the accent; an MCP tool comes
				// from an outside server and reads as informational, an ad-hoc one is deliberately quiet.
				ToolSource.Script => (Locale.GetKey("tool.source.script"), AddonCardNamePrefixKind.Accent),
				ToolSource.MCP => (Locale.GetKey("tool.source.mcp"), AddonCardNamePrefixKind.Info),
				ToolSource.AdHoc => (Locale.GetKey("tool.source.ad-hoc"), AddonCardNamePrefixKind.Muted),
				_ => (null, AddonCardNamePrefixKind.Default)
			};

		/// <inheritdoc/>
		protected override void AddHeaderElements(AddonCardContext<ToolInfo, ToolChange> context, List<IAddonCardElement> elements)
		{
			elements.Add(CreateApprovalChange(context));
		}

		/// <inheritdoc/>
		protected override void AddBlocks(AddonCardContext<ToolInfo, ToolChange> context, List<IAddonCardElement> elements)
		{
			var footprint = context.Services.GetRequiredService<AddonFootprintService>();

			AddFootprintBlock(context, elements, () => footprint.ForTool(context.Addon),
				() => AddonPromptRung.Body, order: BlockOrder - 10);

			AddParametersBlock(context, elements);

			elements.Add(new AddonCardToolPolicyMaskBlock(context) { Order = BlockOrder + 10 });

			elements.Add(new AddonCardToolAdvisorBlock(context) { Order = BlockOrder + 12 });

			elements.Add(new AddonCardBlock
			{
				Order = BlockOrder + 15,
				Title = Locale.GetKey("card.tools.arguments"),
				Visibility = AddonCardBlockVisibility.Collapsible,
				ToggleIcon = MaterialIconKind.CodeBraces,
				ToggleToolTip = Locale.GetKey("card.tools.arguments.toggle"),
				Content = new AddonCardBodyTextViewModel(context.Addon.ArgumentSchema.ToJsonString(_argumentSchemaSerializationOptions))
			});

			if (context.Addon.Specifier is not null)
				elements.Add(new AddonCardToolSpecifiersBlock(context) { Order = BlockOrder + 20 });
		}

		/// <inheritdoc/>
		protected override void AddGroupHeaderChanges(AddonGroupCardContext<ToolInfo, ToolChange> context, List<IAddonCardElement> elements)
		{
			base.AddGroupHeaderChanges(context, elements);

			elements.Add(new AddonCardGroupSelectorChange<ToolApprovalLevel?>(context.Children, _approvalOptions,
				Locale.GetKey("card.group.mixed"))
			{
				Order = HeaderOrder + 1
			});
		}

		private static AddonCardSelectorChange<ToolInfo, ToolChange, ToolApprovalLevel?> CreateApprovalChange(
			AddonCardContext<ToolInfo, ToolChange> context)
		{
			return new AddonCardSelectorChange<ToolInfo, ToolChange, ToolApprovalLevel?>(
				context,
				_approvalOptions,
				getReference: tool => tool.ApprovalLevel
					?? (context.SetConfig as ToolsetConfiguration)?.DefaultApprovalLevel
					?? ToolApprovalLevel.PolicyBased,
				getOverride: change => change.ApprovalLevel,
				setOverride: (change, value) => change.ApprovalLevel = value)
			{
				Order = HeaderOrder + 1,
				IsShownLeft = false
			};
		}
	}
}
