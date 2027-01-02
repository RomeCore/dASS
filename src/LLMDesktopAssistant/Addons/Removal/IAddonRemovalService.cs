namespace LLMDesktopAssistant.Addons.Removal
{
	/// <summary>
	/// Removes an addon: its file, the directory it owns and whatever the addon kind keeps outside the file.
	/// </summary>
	public interface IAddonRemovalService
	{
		/// <summary>
		/// Gets a value indicating whether the addon may be removed: it is backed by an existing file the user
		/// owns, not by a pack of somebody else.
		/// </summary>
		/// <param name="addon">The addon to check.</param>
		bool CanRemove<TAddon>(TAddon addon) where TAddon : AddonBase<TAddon>;

		/// <summary>
		/// Removes the addon: releases the data its kind keeps outside the file, then deletes the file and the
		/// directory the addon owns.
		/// </summary>
		/// <param name="addon">The addon to remove.</param>
		/// <param name="cancellationToken">The cancellation token to use for this operation.</param>
		/// <returns><see langword="true"/> when the addon was removed; <see langword="false"/> when it may not be.</returns>
		Task<bool> RemoveAsync<TAddon>(TAddon addon, CancellationToken cancellationToken = default) where TAddon : AddonBase<TAddon>;
	}
}
