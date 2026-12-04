namespace LLMDesktopAssistant.LLM.Settings
{
	/// <summary>
	/// Represents the auto-summarization options group of a chat: the trigger token threshold and the
	/// number of last rounds to ignore.
	/// </summary>
	/// <remarks>
	/// The summarizer model is not here: it is a model choice and lives in
	/// <see cref="ModelSelectionSettings.Models"/> under <see cref="ModelRole.Summarization"/>.
	/// </remarks>
	public class SummarizationOptionsSettings : NotifyPropertyChanged
	{
		private bool _summarizationEnabled = false;
		/// <summary>
		/// Whether auto-summarization is enabled.
		/// Auto summarization triggers when total usage tokens exceeds a certain threshold (<see cref="SummarizationOptionsSettings.SummarizationTriggerTokens"/>).
		/// </summary>
		public bool AutoSummarizationEnabled
		{
			get => _summarizationEnabled;
			set => SetProperty(ref _summarizationEnabled, value);
		}

		private int _summarizationTriggerTokens = 102400; // 100k tokens by default
		/// <summary>
		/// The number of tokens that must be reached before auto-summarization is triggered.
		/// </summary>
		public int SummarizationTriggerTokens
		{
			get => _summarizationTriggerTokens;
			set => SetProperty(ref _summarizationTriggerTokens, value);
		}

		private int _ignoreLastRounds = 3;
		/// <summary>
		/// The number of turns that will be ignored when auto-summarizing.
		/// </summary>
		public int IgnoreLastRounds
		{
			get => _ignoreLastRounds;
			set => SetProperty(ref _ignoreLastRounds, value);
		}

	}
}
