using LLMDesktopAssistant.Services;

namespace LLMDesktopAssistant.Addons.Removal
{
	/// <inheritdoc cref="IAddonRemovalService"/>
	/// <remarks>
	/// The service knows nothing about concrete addon kinds: the kind-specific part of a removal is a
	/// <see cref="IAddonDataReleaser{TAddon}"/> the kind registers for itself.
	/// </remarks>
	[Service(typeof(IAddonRemovalService))]
	public class AddonRemovalService(IServiceProvider services) : IAddonRemovalService
	{
		/// <inheritdoc/>
		public bool CanRemove<TAddon>(TAddon addon) where TAddon : AddonBase<TAddon>
		{
			if (string.IsNullOrEmpty(addon.Path) || !File.Exists(addon.Path))
				return false;

			return addon.SourcePack?.Source switch
			{
				null => true,
				AddonPackSource.AppData or AddonPackSource.UserAgentsHome or AddonPackSource.WorkingDirectory
					or AddonPackSource.AgentsHome => true,
				_ => false
			};
		}

		/// <inheritdoc/>
		public async Task<bool> RemoveAsync<TAddon>(TAddon addon, CancellationToken cancellationToken = default)
			where TAddon : AddonBase<TAddon>
		{
			if (!CanRemove(addon) || addon.Path is not { Length: > 0 } path)
				return false;

			if (services.GetService<IAddonDataReleaser<TAddon>>() is { } releaser)
				await releaser.ReleaseAsync(addon, cancellationToken);

			File.Delete(path);

			// A full-format addon lives in a directory of its own: the directory goes with its leftovers (assets,
			// a memory block's database). A short-format one shares the directory of its kind with its siblings,
			// so only the now-empty directory may go.
			var home = addon.HomeDirectory;
			if (!string.IsNullOrEmpty(home) && Directory.Exists(home))
			{
				if (IsDedicatedHome(addon, path, home))
					Directory.Delete(home, recursive: true);
				else if (!Directory.EnumerateFileSystemEntries(home).Any())
					Directory.Delete(home);
			}

			return true;
		}

		/// <summary>
		/// Gets a value indicating whether the directory holding the addon file belongs to the addon alone. A
		/// full-format addon lives in a folder named after it; a short-format one lives next to its siblings in
		/// the folder of its kind, and that folder must never be removed.
		/// </summary>
		private static bool IsDedicatedHome<TAddon>(TAddon addon, string path, string home)
			where TAddon : AddonBase<TAddon> =>
			string.Equals(Path.GetFileName(home), addon.Name, StringComparison.Ordinal)
			&& !string.Equals(Path.GetFileNameWithoutExtension(path), addon.Name, StringComparison.Ordinal);
	}
}
