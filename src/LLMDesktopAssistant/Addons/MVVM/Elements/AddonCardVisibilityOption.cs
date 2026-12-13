using LLMDesktopAssistant.Localization;
using Material.Icons;

namespace LLMDesktopAssistant.Addons.MVVM.Elements
{
	/// <summary>
	/// One choice of the visibility selector of a card: the state, the localized name shown in the list
	/// and the glyph the collapsed selector shows.
	/// </summary>
	public sealed class AddonCardVisibilityOption
	{
		/// <summary>
		/// Gets the option list every card and group card selects from, from the most announced state to the least.
		/// </summary>
		public static ImmutableList<AddonCardVisibilityOption> Standard { get; } =
		[
			new()
			{
				Value = AddonVisibility.Visible,
				Title = Locale.GetKey("card.state.visibility.visible"),
				Icon = MaterialIconKind.Eye
			},
			new()
			{
				Value = AddonVisibility.NameAnnounced,
				Title = Locale.GetKey("card.state.visibility.name_announced"),
				Icon = MaterialIconKind.EyeOutline
			},
			new()
			{
				Value = AddonVisibility.Adaptive,
				Title = Locale.GetKey("card.state.visibility.adaptive"),
				Icon = MaterialIconKind.ThemeLightDark
			},
			new()
			{
				Value = AddonVisibility.Hidden,
				Title = Locale.GetKey("card.state.visibility.hidden"),
				Icon = MaterialIconKind.EyeOff
			}
		];

		/// <summary>
		/// Gets the visibility the option stands for.
		/// </summary>
		public required AddonVisibility Value { get; init; }

		/// <summary>
		/// Gets the localized display name of the option, shown only while the list is open.
		/// </summary>
		public required LocaleKeyBase Title { get; init; }

		/// <summary>
		/// Gets the glyph that represents the option, both collapsed and in the list.
		/// </summary>
		public required VisualIconKind Icon { get; init; }
	}
}
