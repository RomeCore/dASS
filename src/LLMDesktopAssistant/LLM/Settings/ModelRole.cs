namespace LLMDesktopAssistant.LLM.Settings
{
	/// <summary>
	/// The role a model plays inside a chat; the key of <see cref="ModelSelectionSettings.Models"/>.
	/// </summary>
	/// <remarks>
	/// The chat model is not a role: it is the flat fallback every role resolves to when its own entry is
	/// empty. Keeping it out of the enum prevents a second source of truth for the same setting.
	/// </remarks>
	public enum ModelRole
	{
		/// <summary>
		/// Agentic routing in the adaptive execution stage.
		/// </summary>
		Router,

		/// <summary>
		/// Agentic tools and sub-agent tasks that drive tool calls.
		/// </summary>
		Tools,

		/// <summary>
		/// Vision and image understanding.
		/// </summary>
		Vision,

		/// <summary>
		/// The agentic advisor that reviews tool confirmations.
		/// </summary>
		Advisor,

		/// <summary>
		/// Conversation summarization and compaction.
		/// </summary>
		Summarization,

		/// <summary>
		/// Chat naming.
		/// </summary>
		Naming,

		/// <summary>
		/// Automatic memory retrieval.
		/// </summary>
		MemoryRetrieval,

		/// <summary>
		/// Automatic memory recording.
		/// </summary>
		MemoryRecording
	}
}
