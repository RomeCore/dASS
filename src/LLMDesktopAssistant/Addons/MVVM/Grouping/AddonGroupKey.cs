using LLMDesktopAssistant.Localization;
using Material.Icons;

namespace LLMDesktopAssistant.Addons.MVVM.Grouping
{
	/// <summary>
	/// The identity and the display data of one group of an addon list.
	/// </summary>
	public sealed class AddonGroupKey
	{
		/// <summary>
		/// Gets the stable identifier of the group, used as the grouping key of the list
		/// (for example <c>category:tool.category.filesystem</c> or <c>pack:C:\...\agents</c>).
		/// </summary>
		public required string Id { get; init; }

		/// <summary>
		/// Gets the display name of the group (the title of the group card).
		/// </summary>
		public required LocaleKeyBase Title { get; init; }

		/// <summary>
		/// Gets the optional description of the group, shown under the title of the group card (the location of a
		/// pack, for example).
		/// </summary>
		public LocaleKeyBase? Description { get; init; }

		/// <summary>
		/// Gets the icon of the group.
		/// </summary>
		public VisualIconKind? Icon { get; init; }

		/// <summary>
		/// Gets a copy of the key with the icon replaced by the one resolved for the assembled group.
		/// </summary>
		public AddonGroupKey WithIcon(VisualIconKind? icon) => new()
		{
			Id = Id,
			Title = Title,
			Description = Description,
			Icon = icon
		};
	}
}
