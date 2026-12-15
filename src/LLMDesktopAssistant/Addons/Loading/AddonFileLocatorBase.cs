using System.Collections;
using System.Runtime.InteropServices;
using LLMDesktopAssistant.Utils.Patterns;

namespace LLMDesktopAssistant.Addons.Loading
{
	public abstract class AddonFileLocatorBase<T> : IAddonFileLocator<T>
	{
		/// <inheritdoc/>
		public abstract string[] Folders { get; }

		/// <inheritdoc/>
		public abstract string[] Extensions { get; }

		/// <inheritdoc/>
		public abstract bool AllowShortFormat { get; }

		/// <inheritdoc/>
		public abstract string? FullFormatName { get; }

		/// <inheritdoc/>
		public virtual GlobPatternMask? ImpactPathMask => null;

		/// <summary>
		/// Whether use a name deduplication mechanism to avoid loading duplicate addons.
		/// If enabled, locator will deduplicate by file name (for short format) and by folder name (for full format),
		/// while priorizing by extensions. When both forms exist for the same addon name,
		/// the full format takes precedence over the short format. <see langword="true"/> by default.
		/// </summary>
		protected virtual bool UseNameDeduplication => true;

		/// <inheritdoc/>
		public IEnumerable<AddonPathInfo> LocateFiles(AddonFileLocatorConfiguration config)
		{
			var folders = new List<AddonPathInfo>();
			var notExistingFolders = new List<AddonPathInfo>();
			foreach (var pack in config.PackPaths ?? [])
			{
				if (Directory.Exists(pack.Path))
					foreach (var folder in Folders)
					{
						var folderPath = Path.Combine(pack.Path, folder);
						if (Directory.Exists(folderPath))
							folders.Add(new AddonPathInfo(folderPath, null, pack.SourcePack));
					}
				else
					notExistingFolders.Add(pack);
			}

			foreach (var folder in config.FolderPaths ?? [])
			{
				if (Directory.Exists(folder.Path))
					folders.Add(folder);
				else
					notExistingFolders.Add(folder);
			}

			var files = new List<AddonPathInfo>();

			if (UseNameDeduplication)
			{
				// key = extension without dot, value = priority (higher number means higher priority)
				var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
				var extensions = new Dictionary<string, int>(comparer);
				var prioritizedPaths = new Dictionary<string, (int, AddonPathInfo)>(comparer);
				for (int i = 0; i < Extensions.Length; i++)
				{
					var ext = Extensions[i].TrimStart('.');
					extensions[ext] = Extensions.Length - i;
				}

				static bool HasPrioritizedForm(bool? existingIsShort, bool newIsShort)
				{
					// existing -> new (implication):
					//
					// existing: full, new: short -> ignore
					// any other case -> add

					if (existingIsShort is true)
						return true;
					return existingIsShort == newIsShort;
				}

				void TryAddFile(string file, bool isShortForm, AddonPackInfo? sourcePack)
				{
					var ext = Path.GetExtension(file)?.TrimStart('.') ?? string.Empty;
					if (extensions.TryGetValue(ext, out var priority))
					{
						// Deduplicate by file name (for short format, e.g. 'skills/my-skill.md')
						// and by folder name (for full format, e.g. 'skills/my-skill/SKILL.md'),
						// so that both forms of the same addon collide on the same key.
						var purePath = isShortForm
							? file[..^ext.Length].TrimEnd('.')
							: Path.GetDirectoryName(file) ?? file;
						if (!prioritizedPaths.TryGetValue(purePath, out var entry) ||
							(entry.Item1 < priority && HasPrioritizedForm(entry.Item2.IsShortForm, isShortForm)))
							prioritizedPaths[purePath] = (priority, new AddonPathInfo(file, isShortForm, sourcePack));
					}
				}

				foreach (var folder in folders)
				{
					if (FullFormatName != null)
					{
						foreach (var directory in Directory.GetDirectories(folder.Path))
						{
							foreach (var file in Directory.GetFiles(directory, $"{FullFormatName}.*", SearchOption.TopDirectoryOnly))
							{
								TryAddFile(file, false, folder.SourcePack);
							}
						}
					}
					if (AllowShortFormat)
					{
						foreach (var file in Directory.GetFiles(folder.Path))
						{
							TryAddFile(file, true, folder.SourcePack);
						}
					}
				}

				foreach (var entry in prioritizedPaths)
					files.Add(entry.Value.Item2);
			}
			else
			{
				var extensions = Extensions.Select(e => e.TrimStart('.')).Distinct().ToHashSet();

				foreach (var folder in folders)
				{
					if (FullFormatName != null)
					{
						foreach (var directory in Directory.GetDirectories(folder.Path))
						{
							foreach (var file in Directory.GetFiles(directory, $"{FullFormatName}.*", SearchOption.TopDirectoryOnly))
							{
								var ext = Path.GetExtension(file)?.TrimStart('.') ?? string.Empty;
								if (extensions.Contains(ext))
									files.Add(new AddonPathInfo(file, false, folder.SourcePack));
							}
						}
					}
					if (AllowShortFormat)
					{
						foreach (var file in Directory.GetFiles(folder.Path))
						{
							var ext = Path.GetExtension(file)?.TrimStart('.') ?? string.Empty;
							if (extensions.Contains(ext))
								files.Add(new AddonPathInfo(file, true, folder.SourcePack));
						}
					}
				}
			}

			files.AddRange(notExistingFolders);
			files.AddRange(config.AddonFiles ?? []);

			return files;
		}
	}
}
