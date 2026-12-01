namespace LLMDesktopAssistant.Tools.Execution.Domain
{
	/// <summary>
	/// What the user asked the advisor to do when they pressed its button.
	/// </summary>
	public enum ToolAdvisorRequest
	{
		/// <summary>
		/// Analyse the call and show the verdict; the user still decides.
		/// </summary>
		Advise,

		/// <summary>
		/// Analyse the call and apply the verdict after the settle delay unless the user acts first.
		/// </summary>
		Decide
	}
}
