namespace LLMDesktopAssistant.Addons.Use
{
	/// <summary>
	/// The service behind <c>addon-use</c>: collects the candidates from every registered use provider,
	/// resolves the requested addon name and routes the use to the provider of the resolved kind.
	/// </summary>
	public interface IAddonUseService
	{
		/// <summary>
		/// Resolves the addon name in the specified context.
		/// </summary>
		AddonUseTarget? Resolve(AddonUseContext context, string name, out string? error);

		/// <summary>
		/// Uses the resolved target.
		/// </summary>
		Task<AddonUseOutcome> UseAsync(AddonUseContext context, AddonUseTarget target,
			CancellationToken cancellationToken = default);
	}
}
