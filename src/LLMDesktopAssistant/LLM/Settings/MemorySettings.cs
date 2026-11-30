namespace LLMDesktopAssistant.LLM.Settings
{
	public class MemorySettings : NotifyPropertyChanged
	{
		private bool _enableMemory;
		public bool EnableMemory
		{
			get => _enableMemory;
			set => SetProperty(ref _enableMemory, value);
		}

		private bool _manualControlEnabled = true;
		/// <summary>
		/// Gets or sets a value indicating whether manual agent control (via tools) is enabled.
		/// </summary>
		public bool ManualControlEnabled
		{
			get => _manualControlEnabled;
			set => SetProperty(ref _manualControlEnabled, value);
		}

		private bool _automaticRetrievalEnabled;
		/// <summary>
		/// Gets or sets a value indicating whether automatic retrieval of memory is enabled.
		/// </summary>
		public bool AutomaticRetrievalEnabled
		{
			get => _automaticRetrievalEnabled;
			set => SetProperty(ref _automaticRetrievalEnabled, value);
		}

		private bool _automaticRecordingEnabled;
		/// <summary>
		/// Whether automatic memory recording for the chat is enabled.
		/// </summary>
		public bool AutomaticRecordingEnabled
		{
			get => _automaticRecordingEnabled;
			set => SetProperty(ref _automaticRecordingEnabled, value);
		}

	}
}
