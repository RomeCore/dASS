namespace LLMDesktopAssistant.Tools.Execution.Executors
{
	/// <summary>
	/// The capability a bound method runs as. The binder passes the value to a method that declares a
	/// parameter of this type, so one delegate can serve several capabilities and branch on the call site.
	/// </summary>
	public enum ToolMethodCapability
	{
		/// <summary>
		/// The main executor: the only capability that performs the work and reports its result.
		/// </summary>
		Main,

		/// <summary>
		/// The deprecated preview executor.
		/// </summary>
		Preview,

		/// <summary>
		/// The streaming analyzer, invoked while the arguments are still arriving.
		/// </summary>
		Streaming,

		/// <summary>
		/// The specifier analyzer.
		/// </summary>
		Specifier,

		/// <summary>
		/// The synchronization analyzer.
		/// </summary>
		Sync,

		/// <summary>
		/// The approval initializer.
		/// </summary>
		Approval,

		/// <summary>
		/// The argument recomputer.
		/// </summary>
		Recomputer
	}
}
