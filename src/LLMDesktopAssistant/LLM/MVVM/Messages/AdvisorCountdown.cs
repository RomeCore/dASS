using System.ComponentModel;
using System.Globalization;
using Avalonia.Threading;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.Tools.Execution.Domain;

namespace LLMDesktopAssistant.LLM.MVVM.Messages
{
	/// <summary>
	/// Turns the advisor's countdown window into values the panel can draw: the remaining fraction and the
	/// remaining seconds, updated while the window is open and silent when it is not.
	/// </summary>
	/// <remarks>
	/// A timer, not an animation: the length of the window is only known at run time. It ticks every 50 ms
	/// for the ring and the bar, and the seconds string only changes when its half-second step does, so the
	/// heading is not rebuilt twenty times a second.
	/// </remarks>
	public sealed class AdvisorCountdown : ViewModelBase
	{
		private static readonly TimeSpan tickInterval = TimeSpan.FromMilliseconds(50);

		private readonly ToolCall _call;
		private readonly DispatcherTimer? _timer;

		private double _progress;
		private string _seconds = "0.0";

		/// <summary>
		/// Initializes the countdown of one call and starts listening to its stages.
		/// </summary>
		/// <param name="call">The call whose advisor window is projected.</param>
		public AdvisorCountdown(ToolCall call)
		{
			_call = call;
			_call.Advisor.PropertyChanged += OnAdvisorPropertyChanged;

			if (Dispatcher.UIThread.CheckAccess())
			{
				_timer = new DispatcherTimer { Interval = tickInterval };
				_timer.Tick += OnTick;
			}

			Update();

			// The stage can be open before the card exists: pick it up instead of waiting for the next change.
			if (HasCountdown)
				_timer?.Start();
		}

		/// <summary>
		/// Gets the remaining share of the window, 1 at its start and 0 at its end.
		/// </summary>
		public double Progress
		{
			get => _progress;
			private set => SetProperty(ref _progress, value);
		}

		/// <summary>
		/// Gets the remaining time as seconds with one decimal, stepping by half a second.
		/// </summary>
		public string Seconds
		{
			get => _seconds;
			private set => SetProperty(ref _seconds, value);
		}

		/// <summary>
		/// Gets whether the current stage has a window to count down.
		/// </summary>
		public bool HasCountdown => _call.Advisor.HasCountdown;

		private void OnAdvisorPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName is not (nameof(ToolAdvisorStateInfo.PhaseStartedAt)
				or nameof(ToolAdvisorStateInfo.PhaseEndsAt)))
				return;

			Update();
			RaisePropertyChanged(nameof(HasCountdown));

			if (_timer is null)
				return;

			if (HasCountdown)
				_timer.Start();
			else
				_timer.Stop();
		}

		private void OnTick(object? sender, EventArgs e)
		{
			Update();

			// The session clears the window when it moves on; this only keeps a drained bar from ticking on.
			if (Progress <= 0)
				_timer?.Stop();
		}

		/// <summary>
		/// Re-reads the window: the fraction for the bar and the half-second step for the text.
		/// </summary>
		private void Update()
		{
			if (_call.Advisor is not { PhaseStartedAt: { } startedAt, PhaseEndsAt: { } endsAt })
			{
				Progress = 0;
				Seconds = "0.0";
				return;
			}

			var now = DateTimeOffset.Now;
			var total = (endsAt - startedAt).TotalSeconds;
			var remaining = Math.Max(0, (endsAt - now).TotalSeconds);

			Progress = total > 0 ? Math.Clamp(remaining / total, 0, 1) : 0;

			var rounded = Math.Round(remaining * 2, MidpointRounding.AwayFromZero) / 2;
			Seconds = rounded.ToString("0.0", CultureInfo.InvariantCulture);
		}

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (!disposing)
				return;

			_call.Advisor.PropertyChanged -= OnAdvisorPropertyChanged;

			if (_timer is not null)
			{
				_timer.Stop();
				_timer.Tick -= OnTick;
			}
		}
	}
}
