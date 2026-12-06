namespace LLMDesktopAssistant.Addons.Search
{
	public enum AddonSearchDetailLevel
	{
		/// <summary>
		/// The level of a distant match: only the name and a single-line description.
		/// </summary>
		Default,

		/// <summary>
		/// The level of a nearer match: the extra fields are shown, while long descriptions, manuals and
		/// schemas stay truncated.
		/// </summary>
		Detailed,

		/// <summary>
		/// The level of the single addon the agent asked about: the whole information is shown untruncated.
		/// </summary>
		Precise
	}
}
