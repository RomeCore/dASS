namespace LLMDesktopAssistant.Tools.Execution.Support
{
	/// <summary>
	/// The shared model-facing descriptions of arguments several script tools declare identically.
	/// </summary>
	public static class ToolArgumentDescriptions
	{
		/// <summary>
		/// The description of the model-written call title.
		/// </summary>
		public const string CallTitle =
			"A short, user-facing title of what this call does, shown in the tool card. Write it in the language of the conversation.";
	}
}
