using Avalonia;
using Avalonia.Controls;

namespace LLMDesktopAssistant.LLM.MVVM.Settings
{
	/// <summary>
	/// The glyph of one tool behaviour, tinted by its severity.
	/// </summary>
	/// <remarks>
	/// The severity-to-role mapping lives here and in <c>Styles/Custom/Behaviour.axaml</c>, so no view model hands
	/// out a brush: a captured brush freezes the theme variant it was created under, and the settings surfaces
	/// capture it in their constructors.
	/// </remarks>
	public partial class ToolBehaviourIcon : UserControl
	{
		/// <summary>
		/// Identifies the <see cref="Flag"/> property.
		/// </summary>
		public static readonly StyledProperty<ToolBehaviourFlagInfo?> FlagProperty =
			AvaloniaProperty.Register<ToolBehaviourIcon, ToolBehaviourFlagInfo?>(nameof(Flag));

		private readonly bool _ready;

		/// <summary>
		/// Initializes a new instance of the <see cref="ToolBehaviourIcon"/> class.
		/// </summary>
		public ToolBehaviourIcon()
		{
			InitializeComponent();
			_ready = true;
			Refresh();
		}

		/// <summary>
		/// Gets or sets the flag the control draws.
		/// </summary>
		public ToolBehaviourFlagInfo? Flag
		{
			get => GetValue(FlagProperty);
			set => SetValue(FlagProperty, value);
		}

		/// <inheritdoc/>
		protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
		{
			base.OnPropertyChanged(change);

			if (_ready && change.Property == FlagProperty)
				Refresh();
		}

		/// <summary>
		/// Applies the glyph and the severity class of the current flag.
		/// </summary>
		private void Refresh()
		{
			var flag = Flag;
			var severity = flag?.Severity;

			Glyph.Kind = flag?.Icon;

			Glyph.Classes.Set("safe", severity is ToolBehaviourSeverity.Safe);
			Glyph.Classes.Set("info", severity is ToolBehaviourSeverity.Info);
			Glyph.Classes.Set("warning", severity is ToolBehaviourSeverity.Warning);
			Glyph.Classes.Set("error", severity is ToolBehaviourSeverity.Error);
			Glyph.Classes.Set("danger", severity is ToolBehaviourSeverity.Danger);
			Glyph.Classes.Set("external", severity is ToolBehaviourSeverity.External);
		}
	}
}
