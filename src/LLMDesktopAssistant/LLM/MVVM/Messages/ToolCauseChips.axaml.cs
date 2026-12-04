using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using LLMDesktopAssistant.LLM.MVVM.Settings;
using LLMDesktopAssistant.Tools;

namespace LLMDesktopAssistant.LLM.MVVM.Messages
{
	/// <summary>
	/// The behaviours that made the policy ask or deny the call, shown as one strip of chips.
	/// </summary>
	/// <remarks>
	/// Owned by the card rather than by the consent row, so the chips outlive the decision: a call the user
	/// refused still says what the question was about.
	/// </remarks>
	public partial class ToolCauseChips : UserControl
	{
		/// <summary>
		/// Identifies the <see cref="Trigger"/> property.
		/// </summary>
		public static readonly StyledProperty<ToolBehaviour?> TriggerProperty =
			AvaloniaProperty.Register<ToolCauseChips, ToolBehaviour?>(nameof(Trigger));

		private readonly bool _ready;

		/// <summary>
		/// Initializes a new instance of the <see cref="ToolCauseChips"/> class.
		/// </summary>
		public ToolCauseChips()
		{
			InitializeComponent();
			_ready = true;
			Refresh();
		}

		/// <summary>
		/// Gets or sets the behaviours that caused the question, or <see langword="null"/> when it was not
		/// policy-caused.
		/// </summary>
		public ToolBehaviour? Trigger
		{
			get => GetValue(TriggerProperty);
			set => SetValue(TriggerProperty, value);
		}

		/// <inheritdoc/>
		protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
		{
			base.OnPropertyChanged(change);

			if (_ready && change.Property == TriggerProperty)
				Refresh();
		}

		/// <summary>
		/// Rebuilds the chips of the current trigger and hides the strip when there is nothing to explain.
		/// </summary>
		private void Refresh()
		{
			ImmutableList<ToolBehaviourFlagInfo> chips = Trigger is { } trigger
				? ToolBehaviourFlagInfo.CreateForFlags(trigger)
				: [];

			List.ItemsSource = chips;
			Strip.IsVisible = chips.Count > 0;
		}
	}
}
