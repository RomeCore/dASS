namespace LLMDesktopAssistant.Tools.Execution.Domain
{
	/// <summary>
	/// The advisor's live stage for one pending confirmation: the stage itself and, when the stage is a
	/// countdown, its window.
	/// </summary>
	/// <remarks>
	/// Reactive and mutable on purpose: the strip and the consent bar read it on every stage change and on
	/// every tick of the countdown. Runtime-only - a reloaded call keeps the default stage, which reads as
	/// "the advisor did not run".
	/// </remarks>
	public sealed class ToolAdvisorStateInfo : NotifyPropertyChanged
	{
		/// <summary>
		/// The current stage of the advisor.
		/// </summary>
		public ToolAdvisorState State
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The moment the current stage started, or <see langword="null"/> when the stage has no countdown.
		/// </summary>
		public DateTimeOffset? PhaseStartedAt
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The moment the current stage ends, or <see langword="null"/> when the stage has no countdown.
		/// </summary>
		public DateTimeOffset? PhaseEndsAt
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// Gets whether the current stage is a countdown with a known end.
		/// </summary>
		public bool HasCountdown => PhaseEndsAt is not null;

		/// <summary>
		/// Moves to a stage and sets or clears its countdown window in the same call, so a stage that has no
		/// end can never keep a stale one.
		/// </summary>
		/// <param name="state">The stage to enter.</param>
		/// <param name="countdown">The known length of the stage, or <see langword="null"/> when it is open-ended.</param>
		public void Transition(ToolAdvisorState state, TimeSpan? countdown = null)
		{
			if (countdown is { } length)
			{
				var startedAt = DateTimeOffset.Now;
				PhaseStartedAt = startedAt;
				PhaseEndsAt = startedAt + length;
			}
			else
			{
				PhaseStartedAt = null;
				PhaseEndsAt = null;
			}

			// Last, so a listener that reacts to the stage already sees the window it belongs to.
			State = state;
		}

		/// <summary>
		/// Clears the countdown window without changing the stage.
		/// </summary>
		public void ClearCountdown()
		{
			PhaseStartedAt = null;
			PhaseEndsAt = null;
		}
	}
}
