using LLMDesktopAssistant.Addons.MVVM;
using LLMDesktopAssistant.LLM.MVVM.Settings;
using LLMDesktopAssistant.Tools.Execution.Domain;

namespace LLMDesktopAssistant.Tools.MVVM.Elements
{
	/// <summary>
	/// The view model of the tool card's advisor block: the per-tool override over the toolset defaults.
	/// </summary>
	[ViewModelFor(typeof(AddonCardToolAdvisorView))]
	public sealed class AddonCardToolAdvisorViewModel(AddonCardToolAdvisorBlock block) : NotifyPropertyChanged
	{
		/// <summary>
		/// Gets the mode options, with "Default" first.
		/// </summary>
		public ImmutableList<AdvisorModeItem> ModeItems { get; } = AdvisorModeItem.AllWithDefault;

		/// <summary>
		/// Gets or sets the tool's mode, or the "Default" entry to inherit the toolset's.
		/// </summary>
		public AdvisorModeItem Mode
		{
			get => ModeItems.First(i => i.Value == block.Advisor?.Mode);
			set
			{
				if (value is null || Mode == value)
					return;

				block.EnsureAdvisor().Mode = value.Value;
				RaisePropertyChanged();
				block.RefreshChanged();
			}
		}

		/// <summary>
		/// Gets or sets whether the tool uses its own delays instead of the toolset's.
		/// </summary>
		public bool OverrideDelays
		{
			get => block.Advisor?.OverrideDelays ?? false;
			set
			{
				if (OverrideDelays == value)
					return;

				block.EnsureAdvisor().OverrideDelays = value;
				RaisePropertyChanged();
				RaisePropertyChanged(nameof(LeadDelay));
				RaisePropertyChanged(nameof(SettleDelay));
				block.RefreshChanged();
			}
		}

		/// <summary>
		/// Gets or sets the delay before the advisor starts, in seconds.
		/// </summary>
		public decimal? LeadDelay
		{
			get => block.Advisor?.LeadDelay is { } delay ? (decimal)delay.TotalSeconds : null;
			set
			{
				if (value is not { } seconds || LeadDelay == value)
					return;

				var advisor = block.EnsureAdvisor();
				advisor.LeadDelay = TimeSpan.FromSeconds((double)Math.Max(0, seconds));
				advisor.OverrideDelays = true;
				RaisePropertyChanged();
				RaisePropertyChanged(nameof(OverrideDelays));
				block.RefreshChanged();
			}
		}

		/// <summary>
		/// Gets or sets the delay before the verdict is applied, in seconds.
		/// </summary>
		public decimal? SettleDelay
		{
			get => block.Advisor?.SettleDelay is { } delay ? (decimal)delay.TotalSeconds : null;
			set
			{
				if (value is not { } seconds || SettleDelay == value)
					return;

				var advisor = block.EnsureAdvisor();
				advisor.SettleDelay = TimeSpan.FromSeconds((double)Math.Max(0, seconds));
				advisor.OverrideDelays = true;
				RaisePropertyChanged();
				RaisePropertyChanged(nameof(OverrideDelays));
				block.RefreshChanged();
			}
		}

		/// <summary>
		/// Gets or sets whether the prompt replaces the toolset one instead of being appended to it.
		/// </summary>
		public bool OverridePrompt
		{
			get => block.Advisor?.OverridePrompt ?? false;
			set
			{
				if (OverridePrompt == value)
					return;

				block.EnsureAdvisor().OverridePrompt = value;
				RaisePropertyChanged();
				block.RefreshChanged();
			}
		}

		/// <summary>
		/// Gets or sets the tool's own instructions for the advisor.
		/// </summary>
		public string? ExtraPrompt
		{
			get => block.Advisor?.ExtraPrompt;
			set
			{
				if (ExtraPrompt == value)
					return;

				block.EnsureAdvisor().ExtraPrompt = value;
				RaisePropertyChanged();
				block.RefreshChanged();
			}
		}

		/// <summary>
		/// Re-reads every field after the change entry was replaced or reset.
		/// </summary>
		public void Refresh()
		{
			RaisePropertyChanged(nameof(Mode));
			RaisePropertyChanged(nameof(OverrideDelays));
			RaisePropertyChanged(nameof(LeadDelay));
			RaisePropertyChanged(nameof(SettleDelay));
			RaisePropertyChanged(nameof(OverridePrompt));
			RaisePropertyChanged(nameof(ExtraPrompt));
		}
	}
}
