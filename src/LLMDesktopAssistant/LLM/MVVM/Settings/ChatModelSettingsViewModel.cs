using System.ComponentModel;

namespace LLMDesktopAssistant.LLM.Settings
{
	/// <summary>
	/// ViewModel for the Models settings tab.
	/// All model selectors are resolved through the effective (inherited) scope, selected via
	/// the inheritance level combo box in the view.
	/// </summary>
	/// <remarks>
	/// The role properties exist only here, not on <see cref="ModelSelectionSettings"/>: the settings class
	/// keeps its models in one dictionary keyed by <see cref="ModelRole"/>, and the view needs one bindable
	/// property per role. A <see langword="null"/> value means "not selected", which resolves to the chat
	/// model at read time.
	/// </remarks>
	[ViewModelFor(typeof(ChatModelSettingsView))]
	public class ChatModelSettingsViewModel : ViewModelBase
	{
		/// <summary>
		/// Gets the underlying model settings.
		/// </summary>
		public ChatModelSettings ModelSettings { get; }

		/// <summary>
		/// Gets the effective model selection resolved by the current inheritance level.
		/// </summary>
		public ModelSelectionSettings EffectiveSelection => ModelSettings.GetEffectiveSelection();

		/// <summary>
		/// Gets or sets the model of the agentic routing role.
		/// </summary>
		public string? RouterModel
		{
			get => EffectiveSelection.TryGetConfigured(ModelRole.Router);
			set => SetRole(ModelRole.Router, value);
		}

		/// <summary>
		/// Gets or sets the model of the agentic tools role.
		/// </summary>
		public string? ToolsModel
		{
			get => EffectiveSelection.TryGetConfigured(ModelRole.Tools);
			set => SetRole(ModelRole.Tools, value);
		}

		/// <summary>
		/// Gets or sets the model of the vision role.
		/// </summary>
		public string? VisionModel
		{
			get => EffectiveSelection.TryGetConfigured(ModelRole.Vision);
			set => SetRole(ModelRole.Vision, value);
		}

		/// <summary>
		/// Gets or sets the model the tool-confirmation advisor runs on.
		/// </summary>
		public string? AdvisorModel
		{
			get => EffectiveSelection.TryGetConfigured(ModelRole.Advisor);
			set => SetRole(ModelRole.Advisor, value);
		}

		/// <summary>
		/// Gets or sets the model used for conversation summarization.
		/// </summary>
		public string? SummarizationModel
		{
			get => EffectiveSelection.TryGetConfigured(ModelRole.Summarization);
			set => SetRole(ModelRole.Summarization, value);
		}

		/// <summary>
		/// Gets or sets the model used for chat naming.
		/// </summary>
		public string? NamingModel
		{
			get => EffectiveSelection.TryGetConfigured(ModelRole.Naming);
			set => SetRole(ModelRole.Naming, value);
		}

		/// <summary>
		/// Gets or sets the model used for automatic memory retrieval.
		/// </summary>
		public string? MemoryRetrievalModel
		{
			get => EffectiveSelection.TryGetConfigured(ModelRole.MemoryRetrieval);
			set => SetRole(ModelRole.MemoryRetrieval, value);
		}

		/// <summary>
		/// Gets or sets the model used for automatic memory recording.
		/// </summary>
		public string? MemoryRecordingModel
		{
			get => EffectiveSelection.TryGetConfigured(ModelRole.MemoryRecording);
			set => SetRole(ModelRole.MemoryRecording, value);
		}

		private InheritanceLevelItem _selectedSelectionInheritance;

		/// <summary>
		/// Gets or sets the inheritance level for the model selection group.
		/// </summary>
		public InheritanceLevelItem SelectedSelectionInheritance
		{
			get => _selectedSelectionInheritance;
			set
			{
				if (SetProperty(ref _selectedSelectionInheritance, value) && value != null)
					ModelSettings.SelectionInheritance = value.Value;
			}
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ChatModelSettingsViewModel"/> class.
		/// </summary>
		/// <param name="settings">The model settings to edit.</param>
		public ChatModelSettingsViewModel(ChatModelSettings settings)
		{
			ModelSettings = settings;

			_selectedSelectionInheritance = InheritanceLevelItem.AllProfile.First(i => i.Value == settings.SelectionInheritance);
			settings.PropertyChanged += ModelSettings_PropertyChanged;
		}

		private void ModelSettings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName != nameof(ChatModelSettings.SelectionInheritance))
				return;

			_selectedSelectionInheritance = InheritanceLevelItem.AllProfile.First(i => i.Value == ModelSettings.SelectionInheritance);
			RaisePropertyChanged(nameof(SelectedSelectionInheritance));
			RaisePropertyChanged(nameof(EffectiveSelection));
			RaiseRoleProperties();
		}

		/// <summary>
		/// Writes the model of one role and refreshes the selectors that read through the same dictionary.
		/// </summary>
		/// <param name="role">The role to write.</param>
		/// <param name="modelName">The selected model, or <see langword="null"/> to clear it.</param>
		private void SetRole(ModelRole role, string? modelName)
		{
			if (EffectiveSelection.TryGetConfigured(role) == modelName)
				return;

			EffectiveSelection.SetModel(role, modelName);
			RaiseRoleProperties();
		}

		/// <summary>
		/// Raises the change notifications of every role property, so the selectors reload the same dictionary.
		/// </summary>
		private void RaiseRoleProperties()
		{
			RaisePropertyChanged(nameof(RouterModel));
			RaisePropertyChanged(nameof(ToolsModel));
			RaisePropertyChanged(nameof(VisionModel));
			RaisePropertyChanged(nameof(AdvisorModel));
			RaisePropertyChanged(nameof(SummarizationModel));
			RaisePropertyChanged(nameof(NamingModel));
			RaisePropertyChanged(nameof(MemoryRetrievalModel));
			RaisePropertyChanged(nameof(MemoryRecordingModel));
		}

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
				ModelSettings.PropertyChanged -= ModelSettings_PropertyChanged;
		}
	}
}
