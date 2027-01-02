namespace LLMDesktopAssistant.Prompting.Context.Providers.HelpPages
{
	/// <summary>
	/// The delta of the help pages section. Every concern is reported by its own field, so that a
	/// delta tells exactly what happened to the help page list.
	/// </summary>
	public class HelpPagesSectionDelta : PromptSectionDeltaBase
	{
		/// <summary>
		/// Whether the section itself appeared in the prompt: the anchor has no state for it,
		/// because the section was disabled when the anchor was created. In that case
		/// <see cref="Items"/> carries the full list of the page paths.
		/// </summary>
		public bool Appeared { get; set; }

		/// <summary>
		/// The full list of the page paths at the moment the section appeared.
		/// Used by the <see cref="Appeared"/> delta and to reconstruct the known state afterwards.
		/// </summary>
		public List<string> Items { get; set; } = [];

		/// <summary>
		/// The page paths that became available.
		/// </summary>
		public List<string> Added { get; set; } = [];

		/// <summary>
		/// The page paths that are no longer available.
		/// </summary>
		public List<string> Removed { get; set; } = [];
	}
}
