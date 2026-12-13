namespace LLMDesktopAssistant.Addons
{
	/// <summary>
	/// How much of an addon the system prompt announces.
	/// </summary>
	/// <remarks>
	/// The members describe what lands in the prompt, not who decides it. <see cref="Adaptive"/> is the only
	/// one whose text depends on the prompt mode: it is announced by name in a hybrid prompt and unannounced
	/// otherwise.
	/// </remarks>
	public enum AddonVisibility : byte
	{
		/// <summary>
		/// The addon is listed in full: its name and description, and its body when its kind has one.
		/// </summary>
		Visible = 0,

		/// <summary>
		/// Only the name is announced, in the hidden list of the section, in every prompt mode.
		/// </summary>
		NameAnnounced,

		/// <summary>
		/// Nothing is announced in any prompt mode. The addon stays reachable through search.
		/// </summary>
		Hidden,

		/// <summary>
		/// Announced by name in a hybrid prompt, unannounced otherwise.
		/// </summary>
		Adaptive
	}
}
