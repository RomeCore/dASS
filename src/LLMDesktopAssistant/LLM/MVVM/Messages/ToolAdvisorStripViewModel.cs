using System.ComponentModel;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Tools;
using LLMDesktopAssistant.Tools.Execution.Domain;

namespace LLMDesktopAssistant.LLM.MVVM.Messages
{
	/// <summary>
	/// The advisor band above the consent row: what the advisor recommends, how long it is still going to
	/// take, that it is analysing, or why it failed.
	/// </summary>
	/// <remarks>
	/// Read-only projection of the chat tool call: the band owns no buttons, the decisions live in the
	/// consent bar. The heading is one inline-markup string, so the decision verb can carry its own role
	/// colour inside the sentence.
	/// </remarks>
	public sealed class ToolAdvisorStripViewModel : ViewModelBase
	{
		private readonly ToolCall _call;

		/// <summary>
		/// Initializes the band for one call.
		/// </summary>
		/// <param name="call">The call whose advisor stage is projected.</param>
		/// <param name="countdown">The countdown of the same call, shared with the consent bar.</param>
		public ToolAdvisorStripViewModel(ToolCall call, AdvisorCountdown countdown)
		{
			_call = call;
			Countdown = countdown;

			_call.Advisor.PropertyChanged += OnAdvisorPropertyChanged;
			_call.PropertyChanged += OnCallPropertyChanged;
			Countdown.PropertyChanged += OnCountdownPropertyChanged;
		}

		/// <summary>
		/// Gets the countdown of the call: the band names it, the consent bar draws it.
		/// </summary>
		public AdvisorCountdown Countdown { get; }

		/// <summary>
		/// Gets whether the band has anything to show.
		/// </summary>
		public bool IsVisible =>
			_call.Advisor.State is ToolAdvisorState.Scheduled or ToolAdvisorState.Analysing
				or ToolAdvisorState.Settling or ToolAdvisorState.Failed
			|| _call.AdvisorVerdict is not null;

		/// <summary>
		/// Gets whether the advisor failed.
		/// </summary>
		public bool IsError => _call.Advisor.State is ToolAdvisorState.Failed;

		/// <summary>
		/// Gets whether the band shows a recommendation, a countdown or an analysis in progress.
		/// </summary>
		public bool IsInformation => IsVisible && !IsError;

		/// <summary>
		/// Gets whether the advisor is analysing right now, so the dots follow the words.
		/// </summary>
		public bool IsThinking => _call.Advisor.State is ToolAdvisorState.Analysing;

		/// <summary>
		/// Gets the heading of the band as inline markup: the stage sentence with the decision verb wrapped in
		/// its role class, or the failure reason.
		/// </summary>
		public LocaleKeyBase Heading => _call.Advisor.State switch
		{
			ToolAdvisorState.Scheduled =>
				Locale.GetFormattedKey("tool.advisor.strip.starts_in", Countdown.Seconds),
			ToolAdvisorState.Analysing =>
				Locale.GetKey("tool.advisor.strip.thinking"),
			ToolAdvisorState.Settling =>
				Locale.GetFormattedKey("tool.advisor.strip.settles_in",
					DescribeDecision(_call.AdvisorVerdict?.Decision, future: true), Countdown.Seconds),
			ToolAdvisorState.Failed =>
				Locale.GetFormattedKey("tool.advisor.strip.failed", _call.AdvisorError),
			_ =>
				Locale.GetFormattedKey("tool.advisor.strip.recommends",
					DescribeDecision(_call.AdvisorVerdict?.Decision, future: false))
		};

		/// <summary>
		/// Gets the advisor's explanation, or <see langword="null"/>.
		/// </summary>
		public string? Notes => _call.AdvisorVerdict?.UserFacingNotes;

		/// <summary>
		/// Gets whether there is an explanation to show.
		/// </summary>
		public bool HasNotes => !IsError && !string.IsNullOrWhiteSpace(Notes);

		/// <summary>
		/// Wraps the decision verb in the role class of the decision, so the same sentence carries the colour
		/// and the weight of what it says.
		/// </summary>
		/// <param name="decision">The decision the verb names, or <see langword="null"/>.</param>
		/// <param name="future">Whether the verb is the form the countdown needs ("will approve") or the
		/// infinitive the recommendation needs ("to approve").</param>
		/// <returns>The markup fragment for the sentence template.</returns>
		private static string DescribeDecision(ToolPolicyDecision? decision, bool future)
		{
			var (key, role) = (decision, future) switch
			{
				(ToolPolicyDecision.Approve, true) => ("tool.advisor.decision.will.approve", "success"),
				(ToolPolicyDecision.Approve, false) => ("tool.advisor.decision.approve", "success"),
				(ToolPolicyDecision.Disallow, true) => ("tool.advisor.decision.will.reject", "danger"),
				(ToolPolicyDecision.Disallow, false) => ("tool.advisor.decision.reject", "danger"),
				_ => ("tool.advisor.decision.ask", "warning")
			};

			return $"<{role}:**{Locale.Get(key)}**>";
		}

		private void OnAdvisorPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName is nameof(ToolAdvisorStateInfo.State))
				RaisePropertyChanged(null);
		}

		private void OnCountdownPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName is nameof(AdvisorCountdown.Seconds))
				RaisePropertyChanged(nameof(Heading));
		}

		private void OnCallPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName is not (nameof(ToolCall.AdvisorVerdict) or nameof(ToolCall.AdvisorError)))
				return;

			RaisePropertyChanged(null);
		}

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (!disposing)
				return;

			_call.Advisor.PropertyChanged -= OnAdvisorPropertyChanged;
			_call.PropertyChanged -= OnCallPropertyChanged;
			Countdown.PropertyChanged -= OnCountdownPropertyChanged;
		}
	}
}
