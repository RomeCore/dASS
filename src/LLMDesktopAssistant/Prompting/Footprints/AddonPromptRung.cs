namespace LLMDesktopAssistant.Prompting.Footprints
{
	/// <summary>
	/// One level of the footprint ladder: what the prompt contains for an addon at that level.
	/// </summary>
	/// <remarks>
	/// The members are cumulative - a higher one includes everything a lower one pays for. Not every addon
	/// kind has every level: a sub-agent has no body in the prompt, and a tool has no level between its name
	/// and its whole definition.
	/// </remarks>
	public enum AddonPromptRung
	{
		/// <summary>
		/// Nothing at all: the addon costs no prompt tokens.
		/// </summary>
		Hidden,

		/// <summary>
		/// The name only, as a line of the by-name list of the section.
		/// </summary>
		Name,

		/// <summary>
		/// The name and the description.
		/// </summary>
		Description,

		/// <summary>
		/// The name, the description and the body of the addon kind - the argument schema, for a tool.
		/// </summary>
		Body
	}
}
