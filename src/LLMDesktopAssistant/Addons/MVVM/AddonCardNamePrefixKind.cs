namespace LLMDesktopAssistant.Addons.MVVM
{
	/// <summary>
	/// The theme role the name prefix of a card is painted with. The view maps a kind onto the colour roles of
	/// the theme, so the prefix follows a theme variant switch instead of freezing a brush.
	/// </summary>
	public enum AddonCardNamePrefixKind
	{
		/// <summary>
		/// The neutral ink: the prefix is a label, not a highlight.
		/// </summary>
		Default,

		/// <summary>
		/// The accent role: the most prominent prefix, for the kind of addon that is edited here.
		/// </summary>
		Accent,

		/// <summary>
		/// The informational status role: a prefix that comes from the outside world.
		/// </summary>
		Info,

		/// <summary>
		/// The tertiary ink: a prefix that is deliberately quiet.
		/// </summary>
		Muted
	}
}
