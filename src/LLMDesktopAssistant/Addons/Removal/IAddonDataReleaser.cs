namespace LLMDesktopAssistant.Addons.Removal
{
	/// <summary>
	/// The kind-specific part of an addon removal: releases the state the addon kind keeps outside its file.
	/// </summary>
	/// <remarks>
	/// A kind that keeps nothing outside the file registers nothing. Almost every kind falls into that group,
	/// which is why the removal service asks for a releaser instead of knowing the kinds.
	/// </remarks>
	/// <typeparam name="TAddon">The addon type this releaser serves.</typeparam>
	public interface IAddonDataReleaser<TAddon>
	{
		/// <summary>
		/// Releases the state the addon keeps outside its file, right before the file is deleted.
		/// </summary>
		/// <param name="addon">The addon being removed.</param>
		/// <param name="cancellationToken">The cancellation token to use for this operation.</param>
		Task ReleaseAsync(TAddon addon, CancellationToken cancellationToken = default);
	}
}
