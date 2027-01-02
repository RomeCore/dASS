using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.Loading;
using LLMDesktopAssistant.LLM.Settings;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.MVVM;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Services.Instances;
using LLMDesktopAssistant.Settings.Application;
using LLMDesktopAssistant.Utils;
using Material.Icons;

namespace LLMDesktopAssistant.LLM.MVVM.Settings;

/// <summary>
/// ViewModel for the chat-level addon settings: addon sources, additional pack paths and configurable addon packs.
/// </summary>
[ViewModelFor(typeof(ChatAddonsSettingsView))]
public class ChatAddonsSettingsViewModel : ViewModelBase
{
	private readonly IAddonPackLocator _packLocator;
	private readonly IExplorerOpener? _explorerOpener;
	private readonly ImmutableList<IAddonTypeDescriptor> _addonTypeDescriptors = [];
	private readonly RangeObservableCollection<string>? _additionalSearchFolders;

	/// <summary>
	/// Gets the underlying chat addon settings.
	/// </summary>
	public ChatAddonSettings Settings { get; }

	/// <summary>
	/// Gets the read-only list of folders that are searched for addon packs.
	/// </summary>
	public ImmutableArray<string> SearchFolders { get; }

	/// <summary>
	/// Gets the global additional search folders. These are stored in the application settings
	/// and shared across ALL chats (all chat profiles).
	/// </summary>
	public RangeObservableCollection<string>? GlobalAdditionalSearchFolders => _additionalSearchFolders;

	// ===================================
	// === Effective values            ===
	// ===================================

	/// <summary>
	/// Gets the effective working directories group of the addon settings.
	/// </summary>
	public AddonWorkingDirectoriesSettings EffectiveWorkingDirectories => Settings.GetEffectiveWorkingDirectories();

	/// <summary>
	/// Gets or sets the effective value indicating whether addons are fetched from all working directories.
	/// </summary>
	public bool EffectiveFetchFromAllWorkingDirectories
	{
		get => EffectiveWorkingDirectories.FetchFromAllWorkingDirectories;
		set
		{
			if (EffectiveWorkingDirectories.FetchFromAllWorkingDirectories != value)
			{
				EffectiveWorkingDirectories.FetchFromAllWorkingDirectories = value;
				RaisePropertyChanged();
			}
		}
	}

	/// <summary>
	/// Gets or sets the effective value indicating whether working directories are used as addon packs.
	/// </summary>
	public bool EffectiveUseWorkingDirectoriesAsPacks
	{
		get => EffectiveWorkingDirectories.UseWorkingDirectoriesAsPacks;
		set
		{
			if (EffectiveWorkingDirectories.UseWorkingDirectoriesAsPacks != value)
			{
				EffectiveWorkingDirectories.UseWorkingDirectoriesAsPacks = value;
				RaisePropertyChanged();
			}
		}
	}

	/// <summary>
	/// Gets the effective additional pack paths collection.
	/// </summary>
	public RangeObservableCollection<string> EffectiveAdditionalPackPaths => Settings.GetEffectiveAdditionalPackPaths();

	/// <summary>
	/// Gets the effective additional addon sources dictionary by addon type.
	/// </summary>
	public ObservableDictionary<string, AddonSourcesSettings> EffectiveAddonSources => Settings.GetEffectiveAddonSources();

	/// <summary>
	/// Gets the effective addon packs settings.
	/// </summary>
	public AddonPacksSettings EffectivePacks => Settings.GetEffectivePacks();

	// ===================================
	// === Inheritance selectors       ===
	// ===================================

	private InheritanceLevelItem _selectedWorkingDirectoriesInheritance;
	/// <summary>
	/// Gets or sets the inheritance level for the working directories group
	/// ('fetch from all working directories' and 'use working directories as packs').
	/// </summary>
	public InheritanceLevelItem SelectedWorkingDirectoriesInheritance
	{
		get => _selectedWorkingDirectoriesInheritance;
		set
		{
			if (SetProperty(ref _selectedWorkingDirectoriesInheritance, value) && value != null)
			{
				Settings.WorkingDirectoriesInheritance = value.Value;
				RaisePropertyChanged(nameof(EffectiveFetchFromAllWorkingDirectories));
				RaisePropertyChanged(nameof(EffectiveUseWorkingDirectoriesAsPacks));
			}
		}
	}

	private InheritanceLevelItem _selectedPackPathsInheritance;
	/// <summary>
	/// Gets or sets the inheritance level for the additional pack paths.
	/// </summary>
	public InheritanceLevelItem SelectedPackPathsInheritance
	{
		get => _selectedPackPathsInheritance;
		set
		{
			if (SetProperty(ref _selectedPackPathsInheritance, value) && value != null)
			{
				Settings.AdditionalPackPathsInheritance = value.Value;
				RaisePropertyChanged(nameof(EffectiveAdditionalPackPaths));
			}
		}
	}

	private InheritanceLevelItem _selectedAddonSourcesInheritance;
	/// <summary>
	/// Gets or sets the inheritance level for the additional addon sources.
	/// </summary>
	public InheritanceLevelItem SelectedAddonSourcesInheritance
	{
		get => _selectedAddonSourcesInheritance;
		set
		{
			if (SetProperty(ref _selectedAddonSourcesInheritance, value) && value != null)
			{
				Settings.AddonSourcesInheritance = value.Value;
				RaisePropertyChanged(nameof(EffectiveAddonSources));
				RefreshSourceItems();
			}
		}
	}

	private InheritanceLevelItem _selectedPacksInheritance;
	/// <summary>
	/// Gets or sets the inheritance level for the addon packs settings.
	/// </summary>
	public InheritanceLevelItem SelectedPacksInheritance
	{
		get => _selectedPacksInheritance;
		set
		{
			if (SetProperty(ref _selectedPacksInheritance, value) && value != null)
			{
				Settings.PacksInheritance = value.Value;
				RaisePropertyChanged(nameof(EffectivePacks));
				RefreshPackItems();
			}
		}
	}

	// ===================================
	// === Addon packs                 ===
	// ===================================

	private RangeObservableCollection<AddonPackItemViewModel> _packs = [];
	private ImmutableList<AddonPackInfo> _allPackInfos = [];
	private ImmutableList<AddonPackItemViewModel> _allPackItems = [];
	/// <summary>
	/// Gets the visible list of addon packs, filtered by <see cref="SelectedPackFilter"/> and <see cref="SearchText"/>.
	/// </summary>
	public RangeObservableCollection<AddonPackItemViewModel> Packs => _packs;

	private RangeObservableCollection<AddonPackFilterItem> _packFilters = [];
	/// <summary>
	/// Gets the available pack filters: 'All', 'Configurable' and one per each present pack source.
	/// </summary>
	public RangeObservableCollection<AddonPackFilterItem> PackFilters => _packFilters;

	private AddonPackFilterItem _selectedPackFilter = AddonPackFilterItem.All;
	/// <summary>
	/// Gets or sets the active pack filter.
	/// </summary>
	public AddonPackFilterItem SelectedPackFilter
	{
		get => _selectedPackFilter;
		set
		{
			if (SetProperty(ref _selectedPackFilter, value) && value != null)
				RefreshPacksView();
		}
	}

	private string _searchText = "";
	/// <summary>
	/// Gets or sets the pack search text, matching pack names and paths.
	/// </summary>
	public string SearchText
	{
		get => _searchText;
		set
		{
			if (SetProperty(ref _searchText, value ?? ""))
				RefreshPacksView();
		}
	}

	/// <summary>
	/// Gets or sets a value indicating whether packs are enabled by default.
	/// </summary>
	public bool EnablePacksByDefault
	{
		get => EffectivePacks.EnablePacksByDefault;
		set
		{
			if (EffectivePacks.EnablePacksByDefault != value)
			{
				EffectivePacks.EnablePacksByDefault = value;
				RaisePropertyChanged();
				RefreshPackItems();
			}
		}
	}

	// ===================================
	// === Additional sources per type ===
	// ===================================

	private RangeObservableCollection<AddonSourceItemViewModel> _addonSourceItems = [];
	/// <summary>
	/// Gets the list of addon source groups by addon type.
	/// </summary>
	public RangeObservableCollection<AddonSourceItemViewModel> AddonSourceItems => _addonSourceItems;

	
	// ===================================
	// === Commands                    ===
	// ===================================

	/// <summary>
	/// Gets the command that adds a new additional pack path.
	/// </summary>
	public ICommand AddPackPathCommand { get; }

	/// <summary>
	/// Gets the command that removes an additional pack path.
	/// </summary>
	public ICommand RemovePackPathCommand { get; }

	/// <summary>
	/// Gets the command that opens a folder picker for selecting an addon pack directory.
	/// </summary>
	public ICommand BrowsePackPathCommand { get; }

	/// <summary>
	/// Gets the command that adds a new global additional search folder.
	/// </summary>
	public ICommand AddGlobalSearchFolderCommand { get; }

	/// <summary>
	/// Gets the command that removes a global additional search folder.
	/// </summary>
	public ICommand RemoveGlobalSearchFolderCommand { get; }

	/// <summary>
	/// Gets the command that opens a path in the system file explorer.
	/// </summary>
	public ICommand OpenPathCommand { get; }

	/// <summary>
	/// Gets the command that refreshes the list of configurable addon packs.
	/// </summary>
	public ICommand RefreshPacksCommand { get; }

	
	/// <summary>
	/// Initializes a new instance of the <see cref="ChatAddonsSettingsViewModel"/> class.
	/// </summary>
	/// <param name="settings">The chat addon settings.</param>
	/// <param name="packLocator">The pack locator providing configurable packs, or <see langword="null"/>.</param>
	/// <param name="foldersProvider">The provider of addon search folders, or <see langword="null"/>.</param>
	/// <param name="addonTypeDescriptors">The registered addon type descriptors, or <see langword="null"/> to use none.</param>
	public ChatAddonsSettingsViewModel(
		ChatAddonSettings settings,
		IAddonPackLocator packLocator,
		IEnumerable<IAddonTypeDescriptor> addonTypeDescriptors,
		IAddonPackSearchFoldersProvider? foldersProvider = null)
	{
		Settings = settings;
		_packLocator = packLocator;
		_explorerOpener = ServiceRegistry.Provider.GetService<IExplorerOpener>();
		_addonTypeDescriptors = addonTypeDescriptors?.DistinctBy(d => d.Type).ToImmutableList() ?? [];

		SearchFolders = foldersProvider?.GetSearchFolders().ToImmutableArray() ?? [];

		_additionalSearchFolders = ApplicationSettingsAccessor.ApplicationSettings.InheritedChatSettings.Addons.AdditionalSearchFolders;

		_selectedWorkingDirectoriesInheritance = InheritanceLevelItem.AllProfile.First(i => i.Value == settings.WorkingDirectoriesInheritance);
		_selectedPackPathsInheritance = InheritanceLevelItem.AllProfile.First(i => i.Value == settings.AdditionalPackPathsInheritance);
		_selectedAddonSourcesInheritance = InheritanceLevelItem.AllProfile.First(i => i.Value == settings.AddonSourcesInheritance);
		_selectedPacksInheritance = InheritanceLevelItem.AllProfile.First(i => i.Value == settings.PacksInheritance);
		settings.PropertyChanged += Settings_PropertyChanged;

		AddPackPathCommand = new RelayCommand(() => EffectiveAdditionalPackPaths.Add(string.Empty));
		RemovePackPathCommand = new RelayCommand<string?>(path =>
		{
			if (path != null)
				EffectiveAdditionalPackPaths.Remove(path);
		});

		AddGlobalSearchFolderCommand = new RelayCommand(() => GlobalAdditionalSearchFolders?.Add(string.Empty));
		RemoveGlobalSearchFolderCommand = new RelayCommand<string?>(path =>
		{
			if (path != null)
				GlobalAdditionalSearchFolders?.Remove(path);
		});

		BrowsePackPathCommand = new AsyncRelayCommand<string?>(BrowsePackPathAsync);
		OpenPathCommand = new RelayCommand<string?>(OpenPath);
		RefreshPacksCommand = new RelayCommand(RefreshPacks);
		
		RefreshSourceItems();
		RefreshPacks();
	}

	private void Settings_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
	{
		switch (e.PropertyName)
		{
			case nameof(ChatAddonSettings.WorkingDirectoriesInheritance):
				_selectedWorkingDirectoriesInheritance = InheritanceLevelItem.AllProfile.First(i => i.Value == Settings.WorkingDirectoriesInheritance);
				RaisePropertyChanged(nameof(SelectedWorkingDirectoriesInheritance));
				RaisePropertyChanged(nameof(EffectiveFetchFromAllWorkingDirectories));
				RaisePropertyChanged(nameof(EffectiveUseWorkingDirectoriesAsPacks));
				break;

			case nameof(ChatAddonSettings.AdditionalPackPathsInheritance):
				_selectedPackPathsInheritance = InheritanceLevelItem.AllProfile.First(i => i.Value == Settings.AdditionalPackPathsInheritance);
				RaisePropertyChanged(nameof(SelectedPackPathsInheritance));
				RaisePropertyChanged(nameof(EffectiveAdditionalPackPaths));
				break;

			case nameof(ChatAddonSettings.AddonSourcesInheritance):
				_selectedAddonSourcesInheritance = InheritanceLevelItem.AllProfile.First(i => i.Value == Settings.AddonSourcesInheritance);
				RaisePropertyChanged(nameof(SelectedAddonSourcesInheritance));
				RaisePropertyChanged(nameof(EffectiveAddonSources));
				RefreshSourceItems();
				break;

			case nameof(ChatAddonSettings.PacksInheritance):
				_selectedPacksInheritance = InheritanceLevelItem.AllProfile.First(i => i.Value == Settings.PacksInheritance);
				RaisePropertyChanged(nameof(SelectedPacksInheritance));
				RaisePropertyChanged(nameof(EffectivePacks));
				RefreshPackItems();
				break;
		}
	}

	/// <summary>
	/// Refreshes the list of addon packs from the pack locator (rescans the disk).
	/// </summary>
	public void RefreshPacks()
	{
		_packLocator.Invalidate();
		_allPackInfos = _packLocator.GetAllPacks().ToImmutableList();

		RefreshPackItems();
		RefreshPackFilters();
	}

	/// <summary>
	/// Rebuilds the pack item view models from the cached pack infos and reapplies the current filter.
	/// </summary>
	private void RefreshPackItems()
	{
		_allPackItems = _allPackInfos
			.Select(p => new AddonPackItemViewModel(p, () => IsPackEnabled(p), enabled => SetPackEnabled(p, enabled)))
			.ToImmutableList();

		RefreshPacksView();
	}

	/// <summary>
	/// Rebuilds the source-based filters from the cached pack infos.
	/// </summary>
	private void RefreshPackFilters()
	{
		var filters = new List<AddonPackFilterItem>
		{
			AddonPackFilterItem.All,
			AddonPackFilterItem.Configurable
		};

		foreach (var source in _allPackInfos.Select(p => p.Source).Distinct().OrderBy(s => s))
		{
			var filter = AddonPackFilterItem.ForSource(source);
			if (!filters.Contains(filter))
				filters.Add(filter);
		}

		var previous = _selectedPackFilter;
		_packFilters.Reset(filters);
		_selectedPackFilter = filters.FirstOrDefault(f => f == previous) ?? AddonPackFilterItem.All;
		RaisePropertyChanged(nameof(SelectedPackFilter));
		RefreshPacksView();
	}

	/// <summary>
	/// Reapplies the active filter and search text to the visible packs list.
	/// </summary>
	private void RefreshPacksView()
	{
		var filter = SelectedPackFilter;
		var search = SearchText?.Trim() ?? "";

		_packs.Reset(_allPackItems.Where(item => MatchesPack(item, filter, search)));
		RaisePropertyChanged(nameof(HasPacks));
	}

	private static bool MatchesPack(AddonPackItemViewModel item, AddonPackFilterItem? filter, string search)
	{
		bool byFilter = filter?.Kind switch
		{
			AddonPackFilterKind.Configurable => item.IsConfigurable,
			AddonPackFilterKind.Source => item.Pack.Source == filter.Source,
			_ => true
		};
		if (!byFilter)
			return false;

		if (search.Length == 0)
			return true;

		return item.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
			|| item.Path.Contains(search, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Gets a value indicating whether there are any packs matching the current filter.
	/// </summary>
	public bool HasPacks => _packs.Count > 0;

	private bool IsPackEnabled(AddonPackInfo pack)
	{
		if (EffectivePacks.EnabledPacks.TryGetValue(pack.Path, out var enabled))
			return enabled;
		return EffectivePacks.EnablePacksByDefault;
	}

	private void SetPackEnabled(AddonPackInfo pack, bool enabled)
	{
		EffectivePacks.EnabledPacks[pack.Path] = enabled;
	}

	private void RefreshSourceItems()
	{
		// Self-populate the settings from the registered addon type descriptors:
		// each descriptor gets its own group of additional sources, created on demand.
		var items = _addonTypeDescriptors
			.OrderBy(d => d.NameKey.Value, StringComparer.OrdinalIgnoreCase)
			.Select(d => new AddonSourceItemViewModel(d, EffectiveAddonSources.GetOrAdd(d.Type, _ => new AddonSourcesSettings())))
			.ToImmutableList();

		_addonSourceItems.Reset(items);
	}

	private async Task BrowsePackPathAsync(string? currentPath)
	{
		var result = await App.MainTopLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
		{
			Title = Locale.Get("addon.settings.select_pack_folder"),
			AllowMultiple = false
		});

		if (result.Count > 0)
		{
			var newPath = result[0].Path.LocalPath;
			ReplaceOrSetPath(EffectiveAdditionalPackPaths, currentPath, newPath);
		}
	}

	private void OpenPath(string? path)
	{
		if (string.IsNullOrWhiteSpace(path))
			return;

		_explorerOpener?.OpenPath(path);
	}

	internal static void ReplaceOrSetPath(RangeObservableCollection<string> collection, string? oldValue, string newValue)
	{
		if (string.IsNullOrEmpty(oldValue))
		{
			for (int i = 0; i < collection.Count; i++)
			{
				if (string.IsNullOrEmpty(collection[i]))
				{
					collection[i] = newValue;
					return;
				}
			}
			collection.Add(newValue);
		}
		else
		{
			var index = collection.IndexOf(oldValue);
			if (index >= 0)
				collection[index] = newValue;
			else
				collection.Add(newValue);
		}
	}

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		base.Dispose(disposing);

		if (disposing)
		{
			Settings.PropertyChanged -= Settings_PropertyChanged;
		}
	}
}

/// <summary>
/// ViewModel representing a single addon pack with its enabled state.
/// </summary>
public class AddonPackItemViewModel : NotifyPropertyChanged
{
	private readonly Func<bool> _getEnabled;
	private readonly Action<bool> _setEnabled;

	/// <summary>
	/// Gets the underlying addon pack information.
	/// </summary>
	public AddonPackInfo Pack { get; }

	/// <summary>
	/// Gets a value indicating whether this pack can be enabled or disabled by the user.
	/// Non-configurable (implicit) packs are always enabled.
	/// </summary>
	public bool IsConfigurable => Pack.IsConfigurable;

	/// <summary>
	/// Gets the pack name.
	/// </summary>
	public string Name => Pack.NameKey?.Value ?? Pack.Name;

	/// <summary>
	/// Gets the pack description.
	/// </summary>
	public string? Description => Pack.DescriptionKey?.Value ?? Pack.Description;

	/// <summary>
	/// Gets the pack path.
	/// </summary>
	public string Path => Pack.Path;

	/// <summary>
	/// Gets the icon of the pack: the one its manifest declares, or the generic pack glyph.
	/// </summary>
	public VisualIconKind Icon => Pack.Icon ?? MaterialIconKind.PackageVariant;

	/// <summary>
	/// Gets the localized source display name.
	/// </summary>
	public string SourceDisplay => Locale.Get($"addon.pack.source.{Pack.Source.ToString().ToLowerInvariant()}");

	/// <summary>
	/// Gets a value indicating whether the pack manifest is invalid.
	/// </summary>
	public bool IsManifestInvalid => Pack.IsManifestValid == false;

	/// <summary>
	/// Gets or sets a value indicating whether the pack is enabled.
	/// </summary>
	public bool IsEnabled
	{
		get => _getEnabled();
		set
		{
			if (!IsConfigurable)
				return;

			if (_getEnabled() != value)
			{
				_setEnabled(value);
				RaisePropertyChanged();
			}
		}
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AddonPackItemViewModel"/> class.
	/// </summary>
	/// <param name="pack">The addon pack information.</param>
	/// <param name="getEnabled">The function providing the current enabled state.</param>
	/// <param name="setEnabled">The action setting the enabled state.</param>
	public AddonPackItemViewModel(AddonPackInfo pack, Func<bool> getEnabled, Action<bool> setEnabled)
	{
		Pack = pack;
		_getEnabled = getEnabled;
		_setEnabled = setEnabled;
	}
}

/// <summary>
/// The kind of the pack list filter.
/// </summary>
public enum AddonPackFilterKind
{
	/// <summary>
	/// No filtering - all packs are shown.
	/// </summary>
	All,

	/// <summary>
	/// Only configurable packs are shown.
	/// </summary>
	Configurable,

	/// <summary>
	/// Only packs with a specific source are shown.
	/// </summary>
	Source
}

/// <summary>
/// Represents a pack list filter: 'All', 'Configurable' or a specific pack source.
/// </summary>
public sealed record AddonPackFilterItem(AddonPackFilterKind Kind, AddonPackSource? Source)
{
	/// <summary>
	/// Gets the filter that shows all packs.
	/// </summary>
	public static AddonPackFilterItem All { get; } = new(AddonPackFilterKind.All, null);

	/// <summary>
	/// Gets the filter that shows only configurable packs.
	/// </summary>
	public static AddonPackFilterItem Configurable { get; } = new(AddonPackFilterKind.Configurable, null);

	/// <summary>
	/// Creates a filter that shows only packs with the given source.
	/// </summary>
	public static AddonPackFilterItem ForSource(AddonPackSource source) => new(AddonPackFilterKind.Source, source);

	/// <summary>
	/// Gets the localized display name of the filter.
	/// </summary>
	public string DisplayName => Kind switch
	{
		AddonPackFilterKind.Configurable => Locale.Get("addon.settings.packs.filter.configurable"),
		AddonPackFilterKind.Source when Source != null => Locale.Get($"addon.pack.source.{Source.Value.ToString().ToLowerInvariant()}"),
		_ => Locale.Get("addon.settings.packs.filter.all")
	};
}

/// <summary>
/// ViewModel representing an additional addon sources group for a single addon type.
/// </summary>
public class AddonSourceItemViewModel : NotifyPropertyChanged
{
	/// <summary>
	/// Gets the addon type descriptor.
	/// </summary>
	public IAddonTypeDescriptor Descriptor { get; }

	/// <summary>
	/// Gets the localized display name of the addon type.
	/// </summary>
	public string Name => Descriptor.NameKey.Value;

	/// <summary>
	/// Gets the localized description of the addon type.
	/// </summary>
	public string? Description => Descriptor.DescriptionKey?.Value;

	/// <summary>
	/// Gets the underlying addon sources settings.
	/// </summary>
	public AddonSourcesSettings Sources { get; }

	/// <summary>
	/// Gets the additional directories for this addon type.
	/// </summary>
	public RangeObservableCollection<string> Directories => Sources.AdditionalDirectories;

	/// <summary>
	/// Gets the additional files for this addon type.
	/// </summary>
	public RangeObservableCollection<string> Files => Sources.AdditionalFiles;

	/// <summary>
	/// Gets the command that adds a new directory entry.
	/// </summary>
	public ICommand AddDirectoryCommand { get; }

	/// <summary>
	/// Gets the command that removes a directory entry.
	/// </summary>
	public ICommand RemoveDirectoryCommand { get; }

	/// <summary>
	/// Gets the command that adds a new file entry.
	/// </summary>
	public ICommand AddFileCommand { get; }

	/// <summary>
	/// Gets the command that removes a file entry.
	/// </summary>
	public ICommand RemoveFileCommand { get; }

	/// <summary>
	/// Gets the command that opens a folder picker for an additional directory entry.
	/// </summary>
	public ICommand BrowseDirectoryCommand { get; }

	/// <summary>
	/// Gets the command that opens a file picker for an additional file entry.
	/// </summary>
	public ICommand BrowseFileCommand { get; }

	/// <summary>
	/// Initializes a new instance of the <see cref="AddonSourceItemViewModel"/> class.
	/// </summary>
	/// <param name="descriptor">The addon type descriptor.</param>
	/// <param name="sources">The underlying addon sources settings.</param>
	public AddonSourceItemViewModel(IAddonTypeDescriptor descriptor, AddonSourcesSettings sources)
	{
		Descriptor = descriptor;
		Sources = sources;

		AddDirectoryCommand = new RelayCommand(() => Directories.Add(string.Empty));
		RemoveDirectoryCommand = new RelayCommand<string?>(path =>
		{
			if (path != null)
				Directories.Remove(path);
		});
		BrowseDirectoryCommand = new AsyncRelayCommand<string?>(BrowseDirectoryAsync);

		AddFileCommand = new RelayCommand(() => Files.Add(string.Empty));
		RemoveFileCommand = new RelayCommand<string?>(path =>
		{
			if (path != null)
				Files.Remove(path);
		});
		BrowseFileCommand = new AsyncRelayCommand<string?>(BrowseFileAsync);
	}

	private async Task BrowseDirectoryAsync(string? currentPath)
	{
		var result = await App.MainTopLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
		{
			Title = Locale.Get("addon.settings.select_directory"),
			AllowMultiple = false
		});

		if (result.Count > 0)
			ChatAddonsSettingsViewModel.ReplaceOrSetPath(Directories, currentPath, result[0].Path.LocalPath);
	}

	private async Task BrowseFileAsync(string? currentPath)
	{
		var result = await App.MainTopLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
		{
			Title = Locale.Get("addon.settings.select_file"),
			AllowMultiple = false,
			FileTypeFilter =
			[
				new("All files (*.*)") { Patterns = ["*.*"] }
			]
		});

		if (result.Count > 0)
			ChatAddonsSettingsViewModel.ReplaceOrSetPath(Files, currentPath, result[0].Path.LocalPath);
	}
}
