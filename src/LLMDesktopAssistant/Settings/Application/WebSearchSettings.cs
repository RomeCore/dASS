using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Settings.Application
{
	/// <summary>
	/// Web search settings category of the application: per-engine enable and weight overrides
	/// and the credentials the engines need.
	/// </summary>
	public class WebSearchSettings : ApplicationSettingsCategoryBase
	{
		/// <summary>
		/// Gets or sets the per-engine overrides keyed by the engine name. An engine without an entry
		/// follows the application defaults.
		/// </summary>
		public ObservableDictionary<string, WebSearchEngineSettings> Engines
		{
			get;
			set => SetProperty(ref field, value);
		} = new();
	}

	/// <summary>
	/// Overrides and credential fields of a single search engine. An unspecified override
	/// follows the application default.
	/// </summary>
	public class WebSearchEngineSettings : NotifyPropertyChanged
	{
		private bool? _enabled;

		/// <summary>
		/// Gets or sets the explicit enable state of the engine, or <see langword="null"/> to follow the default.
		/// </summary>
		public bool? Enabled
		{
			get => _enabled;
			set => SetProperty(ref _enabled, value);
		}

		private double? _weight;

		/// <summary>
		/// Gets or sets the explicit ranking weight of the engine, or <see langword="null"/> to follow the default.
		/// </summary>
		public double? Weight
		{
			get => _weight;
			set => SetProperty(ref _weight, value);
		}

		private ObservableDictionary<string, Guid> _keyIds = new();

		/// <summary>
		/// Gets or sets the API key references of the secret fields keyed by the field key, resolved
		/// through <see cref="ApiKeys.IApiKeyManagerService"/>.
		/// </summary>
		public ObservableDictionary<string, Guid> KeyIds
		{
			get => _keyIds;
			set => SetProperty(ref _keyIds, value);
		}

		private ObservableDictionary<string, string> _values = new();

		/// <summary>
		/// Gets or sets the plain (non-secret) credential fields keyed by the field key.
		/// </summary>
		public ObservableDictionary<string, string> Values
		{
			get => _values;
			set => SetProperty(ref _values, value);
		}
	}
}
