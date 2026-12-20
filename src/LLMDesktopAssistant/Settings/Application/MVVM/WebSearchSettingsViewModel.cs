using CommunityToolkit.Mvvm.Input;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Utils;
using LLMDesktopAssistant.Web.Search;
using SearXSharp;

namespace LLMDesktopAssistant.Settings.Application.MVVM
{
	/// <summary>
	/// ViewModel for the search engines settings category: the enable toggle, ranking weight and
	/// credentials of every registered search engine, grouped by category and filtered by name.
	/// </summary>
	[ViewModelFor(typeof(WebSearchSettingsView))]
	public class WebSearchSettingsViewModel : ViewModelBase
	{
		private readonly WebSearchSettings _settings;
		private readonly IWebSearchEngineController _controller;
		private readonly List<WebSearchEngineItemViewModel> _engines;

		/// <summary>
		/// Gets the engine groups shown on the page, one per primary category.
		/// </summary>
		public RangeObservableCollection<WebSearchEngineGroupViewModel> Groups { get; } = [];

		private string _filterText = string.Empty;

		/// <summary>
		/// Gets or sets the text the engine list is filtered by: engine name, display name or category.
		/// </summary>
		public string FilterText
		{
			get => _filterText;
			set
			{
				if (SetProperty(ref _filterText, value ?? string.Empty))
					RebuildGroups();
			}
		}

		/// <summary>
		/// Gets the command that enables every engine.
		/// </summary>
		public IRelayCommand EnableAllCommand { get; }

		/// <summary>
		/// Gets the command that disables every engine.
		/// </summary>
		public IRelayCommand DisableAllCommand { get; }

		/// <summary>
		/// Gets the command that resets the enable state and weights to their defaults.
		/// </summary>
		public IRelayCommand ResetDefaultsCommand { get; }

		/// <summary>
		/// Initializes a new instance of the <see cref="WebSearchSettingsViewModel"/> class.
		/// </summary>
		public WebSearchSettingsViewModel()
		{
			_settings = ApplicationSettingsAccessor.ApplicationSettings.WebSearch;
			_controller = ServiceRegistry.Provider.GetRequiredService<IWebSearchEngineController>();

			_engines = _controller.Engines
				.Select(engine => new WebSearchEngineItemViewModel(engine, _settings, _controller))
				.OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
				.ToList();

			EnableAllCommand = new RelayCommand(() => SetAllEnabled(true));
			DisableAllCommand = new RelayCommand(() => SetAllEnabled(false));
			ResetDefaultsCommand = new RelayCommand(ResetToDefaults);

			RebuildGroups();
		}

		private void SetAllEnabled(bool enabled)
		{
			foreach (var item in _engines)
				item.SetEnabled(enabled, explicitOverride: true);
		}

		private void ResetToDefaults()
		{
			_controller.ResetToDefaults();
			foreach (var item in _engines)
				item.RaiseStateChanged();
		}

		private void RebuildGroups()
		{
			var filter = _filterText.Trim();
			IEnumerable<WebSearchEngineItemViewModel> filtered = _engines;
			if (filter.Length > 0)
			{
				filtered = filtered.Where(item =>
					item.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
					|| item.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase)
					|| item.CategoriesText.Contains(filter, StringComparison.OrdinalIgnoreCase));
			}

			var groups = filtered
				.GroupBy(item => item.PrimaryCategory)
				.OrderBy(group => (int)group.Key)
				.Select(group => new WebSearchEngineGroupViewModel(
					WebSearchEngineItemViewModel.GetCategoryKey(group.Key), group))
				.ToList();

			Groups.Reset(groups);
		}
	}

	/// <summary>
	/// A collapsible group of engines belonging to one search category.
	/// </summary>
	public class WebSearchEngineGroupViewModel : ViewModelBase
	{
		/// <summary>
		/// Gets the localization key of the category title of the group.
		/// </summary>
		public LocaleKeyBase Title { get; }

		/// <summary>
		/// Gets the engines of the group.
		/// </summary>
		public RangeObservableCollection<WebSearchEngineItemViewModel> Engines { get; }

		private bool _isExpanded = true;

		/// <summary>
		/// Gets or sets a value indicating whether the group is expanded.
		/// </summary>
		public bool IsExpanded
		{
			get => _isExpanded;
			set => SetProperty(ref _isExpanded, value);
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="WebSearchEngineGroupViewModel"/> class.
		/// </summary>
		/// <param name="title">The localization key of the category title.</param>
		/// <param name="engines">The engines of the group.</param>
		public WebSearchEngineGroupViewModel(LocaleKeyBase title, IEnumerable<WebSearchEngineItemViewModel> engines)
		{
			Title = title;
			Engines = [.. engines];
		}
	}

	/// <summary>
	/// One search engine row of the settings page: the enable toggle, the weight and the credential fields.
	/// </summary>
	public class WebSearchEngineItemViewModel : ViewModelBase
	{
		private readonly ISearchEngine _engine;
		private readonly WebSearchSettings _settings;
		private readonly IWebSearchEngineController _controller;

		/// <summary>
		/// Gets the unique engine name (the key in the settings and in search requests).
		/// </summary>
		public string Name => _engine.Name;

		/// <summary>
		/// Gets the human-readable name of the engine.
		/// </summary>
		public string DisplayName => _engine.DisplayName;

		/// <summary>
		/// Gets the supported category keys shown as badges.
		/// </summary>
		public IReadOnlyList<LocaleKeyBase> Categories { get; }

		/// <summary>
		/// Gets the localized supported categories as one searchable string.
		/// </summary>
		public string CategoriesText => string.Join(", ", Categories.Select(category => category.Value));

		/// <summary>
		/// Gets the localized capabilities of the engine (paging, time range, safe search).
		/// </summary>
		public IReadOnlyList<LocaleKeyBase> Capabilities { get; }

		/// <summary>
		/// Gets a value indicating whether the engine has any capability to show.
		/// </summary>
		public bool HasCapabilities => Capabilities.Count > 0;

		/// <summary>
		/// Gets the primary category the engine is grouped by.
		/// </summary>
		public SearchCategory PrimaryCategory =>
			_engine.SupportedCategories.Count > 0 ? _engine.SupportedCategories[0] : SearchCategory.Web;

		/// <summary>
		/// Gets the credential fields of the engine.
		/// </summary>
		public IReadOnlyList<WebSearchCredentialFieldViewModel> Credentials { get; }

		/// <summary>
		/// Gets a value indicating whether the engine needs credentials.
		/// </summary>
		public bool HasCredentialFields => Credentials.Count > 0;

		/// <summary>
		/// Gets a value indicating whether credentials are required but not provided.
		/// </summary>
		public bool RequiresKey => HasCredentialFields && !_engine.IsApiKeysProvided;

		/// <summary>
		/// Gets a value indicating whether the engine credentials are provided.
		/// </summary>
		public bool HasKey => HasCredentialFields && _engine.IsApiKeysProvided;

		/// <summary>
		/// Gets or sets a value indicating whether the enable toggle is checked. A change is written
		/// as an explicit override and applied to the engine immediately.
		/// </summary>
		public bool IsEnabled
		{
			get => _engine.Enabled;
			set
			{
				if (_engine.Enabled == value)
					return;
				SetEnabled(value, explicitOverride: true);
			}
		}

		/// <summary>
		/// Gets or sets the ranking weight of the engine. A change is written as an explicit override
		/// and applied to the engine immediately.
		/// </summary>
		public double Weight
		{
			get => _engine.Weight;
			set
			{
				var weight = Math.Clamp(value, 0.1, 10.0);
				if (Math.Abs(_engine.Weight - weight) < 0.0001)
					return;

				var engineSettings = WebSearchEngineCatalog.GetOrCreateEngineSettings(_settings, Name);
				engineSettings.Weight = weight;
				_controller.Apply(_engine);
				RaisePropertyChanged(nameof(Weight));
			}
		}

		private bool _isCredentialsExpanded;

		/// <summary>
		/// Gets or sets a value indicating whether the credentials section is expanded.
		/// </summary>
		public bool IsCredentialsExpanded
		{
			get => _isCredentialsExpanded;
			set => SetProperty(ref _isCredentialsExpanded, value);
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="WebSearchEngineItemViewModel"/> class.
		/// </summary>
		/// <param name="engine">The search engine.</param>
		/// <param name="settings">The web search settings.</param>
		/// <param name="controller">The controller applying the settings to the engine.</param>
		public WebSearchEngineItemViewModel(
			ISearchEngine engine, WebSearchSettings settings, IWebSearchEngineController controller)
		{
			_engine = engine;
			_settings = settings;
			_controller = controller;

			Categories = engine.SupportedCategories
				.Select(GetCategoryKey)
				.ToList();
			var capabilities = new List<LocaleKeyBase>();
			if (engine.SupportsPaging)
				capabilities.Add(Locale.GetKey("appsettings.search.status.paging"));
			if (engine.SupportsTimeRange)
				capabilities.Add(Locale.GetKey("appsettings.search.status.time_range"));
			if (engine.SupportsSafeSearch)
				capabilities.Add(Locale.GetKey("appsettings.search.status.safe_search"));
			Capabilities = capabilities;

			Credentials = WebSearchEngineCatalog.GetCredentialFields(engine.Name)
				.Select(field => new WebSearchCredentialFieldViewModel(field, engine, settings, OnCredentialChanged))
				.ToList();
			_isCredentialsExpanded = !engine.IsApiKeysProvided;
		}

		/// <summary>
		/// Writes the enable override (when requested) and applies the effective state to the engine.
		/// </summary>
		/// <param name="value">The enable state to set.</param>
		/// <param name="explicitOverride">Whether the state is stored as an explicit user override.</param>
		public void SetEnabled(bool value, bool explicitOverride)
		{
			if (explicitOverride)
			{
				var engineSettings = WebSearchEngineCatalog.GetOrCreateEngineSettings(_settings, Name);
				engineSettings.Enabled = value;
			}

			_controller.Apply(_engine);
			RaiseStateChanged();
		}

		/// <summary>
		/// Raises the change notifications of the state derived from the engine.
		/// </summary>
		public void RaiseStateChanged()
		{
			RaisePropertyChanged(nameof(IsEnabled));
			RaisePropertyChanged(nameof(Weight));
			RaisePropertyChanged(nameof(RequiresKey));
			RaisePropertyChanged(nameof(HasKey));
		}

		private void OnCredentialChanged()
		{
			// Credentials flip IsApiKeysProvided, which changes the default enable state of a paid engine.
			_controller.Apply(_engine);
			RaiseStateChanged();
		}

		/// <summary>
		/// Gets the localization key of a search category.
		/// </summary>
		/// <param name="category">The category.</param>
		/// <returns>The localization key.</returns>
		public static LocaleKeyBase GetCategoryKey(SearchCategory category) => Locale.GetKey(category switch
		{
			SearchCategory.Web => "appsettings.search.category.web",
			SearchCategory.Images => "appsettings.search.category.images",
			SearchCategory.Videos => "appsettings.search.category.videos",
			SearchCategory.News => "appsettings.search.category.news",
			SearchCategory.Science => "appsettings.search.category.science",
			SearchCategory.IT => "appsettings.search.category.it",
			SearchCategory.Files => "appsettings.search.category.files",
			SearchCategory.SocialMedia => "appsettings.search.category.socialmedia",
			SearchCategory.Music => "appsettings.search.category.music",
			SearchCategory.Map => "appsettings.search.category.map",
			SearchCategory.Repos => "appsettings.search.category.repos",
			SearchCategory.Packages => "appsettings.search.category.packages",
			_ => "appsettings.search.category.all",
		});
	}

	/// <summary>
	/// One credential field of an engine: either an API key selector (secret) or a plain text field.
	/// </summary>
	public class WebSearchCredentialFieldViewModel : ViewModelBase
	{
		private readonly WebSearchCredentialField _field;
		private readonly ISearchEngine _engine;
		private readonly WebSearchSettings _settings;
		private readonly Action _onChanged;

		/// <summary>
		/// Gets the localization key of the field label.
		/// </summary>
		public LocaleKeyBase LabelKey { get; }

		/// <summary>
		/// Gets the localization key of the placeholder shown while the field is empty.
		/// </summary>
		public LocaleKeyBase? PlaceholderKey { get; }

		/// <summary>
		/// Gets a value indicating whether the field is a secret edited via the API key selector.
		/// </summary>
		public bool IsSecret => _field.IsSecret;

		/// <summary>
		/// Gets a value indicating whether the field is a plain text field.
		/// </summary>
		public bool IsText => !_field.IsSecret;

		/// <summary>
		/// Gets or sets the API key reference of the secret field (<see cref="Guid.Empty"/> when unset).
		/// </summary>
		public Guid ApiKeyId
		{
			get => _settings.Engines.TryGetValue(_engine.Name, out var engineSettings)
				&& engineSettings.KeyIds.TryGetValue(_field.FieldKey, out var id)
					? id
					: Guid.Empty;
			set
			{
				if (ApiKeyId == value)
					return;

				var engineSettings = WebSearchEngineCatalog.GetOrCreateEngineSettings(_settings, _engine.Name);
				if (value == Guid.Empty)
					engineSettings.KeyIds.Remove(_field.FieldKey);
				else
					engineSettings.KeyIds[_field.FieldKey] = value;

				RaisePropertyChanged(nameof(ApiKeyId));
				_onChanged();
			}
		}

		/// <summary>
		/// Gets or sets the value of the plain text field.
		/// </summary>
		public string Text
		{
			get => _settings.Engines.TryGetValue(_engine.Name, out var engineSettings)
				&& engineSettings.Values.TryGetValue(_field.FieldKey, out var value)
					? value
					: string.Empty;
			set
			{
				var text = value ?? string.Empty;
				if (Text == text)
					return;

				var engineSettings = WebSearchEngineCatalog.GetOrCreateEngineSettings(_settings, _engine.Name);
				if (string.IsNullOrWhiteSpace(text))
					engineSettings.Values.Remove(_field.FieldKey);
				else
					engineSettings.Values[_field.FieldKey] = text;

				RaisePropertyChanged(nameof(Text));
				_onChanged();
			}
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="WebSearchCredentialFieldViewModel"/> class.
		/// </summary>
		/// <param name="field">The credential field descriptor.</param>
		/// <param name="engine">The engine the field belongs to.</param>
		/// <param name="settings">The web search settings.</param>
		/// <param name="onChanged">The callback invoked when the field value changes.</param>
		public WebSearchCredentialFieldViewModel(
			WebSearchCredentialField field, ISearchEngine engine, WebSearchSettings settings, Action onChanged)
		{
			_field = field;
			_engine = engine;
			_settings = settings;
			_onChanged = onChanged;
			LabelKey = Locale.GetKey(field.LabelKey);
			PlaceholderKey = field.PlaceholderKey is null ? null : Locale.GetKey(field.PlaceholderKey);
		}
	}
}
