using LLMDesktopAssistant.Prompting.Context.AddonItems;

namespace LLMDesktopAssistant.Prompting.Context.Providers.Skills
{
	/// <summary>
	/// The serializable snapshot of a skill addon tracked by the skills section.
	/// </summary>
	public class SkillItem : AddonSectionItem
	{
		/// <summary>
		/// The path to the skill file (the location hint).
		/// </summary>
		public string? Path { get; set; }

		/// <summary>
		/// Whether the skill is injected as already activated, so the model treats it as a current instruction set.
		/// </summary>
		public bool IsActivated { get; set; } = false;
	}
}
