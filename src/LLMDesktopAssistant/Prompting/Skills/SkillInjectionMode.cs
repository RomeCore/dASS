namespace LLMDesktopAssistant.Prompting.Skills
{
	/// <summary>
	/// What a skill contributes to the system prompt and whether the model treats it as active.
	/// </summary>
	public enum SkillInjectionMode
	{
		/// <summary>
		/// Only inject the skill name and description into the prompt.
		/// </summary>
		Default,

		/// <summary>
		/// Inject the SKILL.md content along with name and description into the prompt.
		/// The model sees the body but the skill is marked as reference material, not as active.
		/// Use for knowledge and background skills.
		/// </summary>
		Full,

		/// <summary>
		/// Inject the SKILL.md content along with name and description into the prompt.
		/// The model treats the skill as active and follows its instructions as its current behaviour.
		/// Use for skills that make the model perform a specific action or change its output style or persona.
		/// 
		/// TODO: Experimental feature - agents understand the auto-activation instructions only sometimes -
		/// manual loading via tool/command still is stronger way to activate.
		/// </summary>
		FullActivated
	}
}
