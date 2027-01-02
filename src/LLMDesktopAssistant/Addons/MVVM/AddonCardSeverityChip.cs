using Avalonia.Media;
using LLMDesktopAssistant.Localization;
using Material.Icons;

namespace LLMDesktopAssistant.Addons.MVVM
{
	/// <inheritdoc cref="IAddonCardSeverityChip"/>
	public class AddonCardSeverityChip : AddonCardElementBase, IAddonCardSeverityChip
	{
		/// <inheritdoc/>
		public bool IsVisible { get; init; } = true;

		/// <inheritdoc/>
		public AddonCardChipSeverity Severity { get; init; }

		/// <inheritdoc/>
		public bool HasBorder { get; init; } = true;

		/// <inheritdoc/>
		public IBrush? Brush { get; init; }

		/// <inheritdoc/>
		public double Opacity { get; init; } = 1;

		/// <inheritdoc/>
		public VisualIconKind? Icon { get; init; }

		/// <inheritdoc/>
		public LocaleKeyBase? Label { get; init; }

		/// <inheritdoc/>
		public LocaleKeyBase? ToolTip { get; init; }

		/// <inheritdoc/>
		public object? Content { get; init; }
	}
}
