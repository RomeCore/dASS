namespace LLMDesktopAssistant.Addons.MVVM
{
	/// <summary>
	/// A chip whose colour comes from its <see cref="Severity"/> rather than from an explicit brush.
	/// </summary>
	/// <remarks>
	/// The card view turns the severity into style classes over the Status roles of the theme, so the chip follows
	/// a theme variant switch. A chip painted by hand keeps using <see cref="IAddonCardChip.Brush"/> instead.
	/// </remarks>
	public interface IAddonCardSeverityChip : IAddonCardChip
	{
		/// <summary>
		/// Gets the semantic severity the chip is painted with.
		/// </summary>
		AddonCardChipSeverity Severity { get; }
	}
}
