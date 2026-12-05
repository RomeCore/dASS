namespace LLMDesktopAssistant.Addons.MVVM
{
	/// <summary>
	/// The semantic severity of an addon card chip.
	/// </summary>
	/// <remarks>
	/// The card view maps a severity onto the Status roles of the theme, so a chip follows a theme variant switch
	/// instead of freezing the brush of the variant that happened to be active when the card was built.
	/// </remarks>
	public enum AddonCardChipSeverity
	{
		/// <summary>
		/// The chip carries no severity and is painted by its own <see cref="IAddonCardChip.Brush"/>.
		/// </summary>
		None,

		/// <summary>
		/// A healthy or completed state.
		/// </summary>
		Success,

		/// <summary>
		/// Something needs attention but is not broken.
		/// </summary>
		Warning,

		/// <summary>
		/// Something is broken.
		/// </summary>
		Error
	}
}
