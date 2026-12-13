using System.Globalization;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Prompting.Footprints;
using Material.Icons;

namespace LLMDesktopAssistant.Addons.MVVM.Elements
{
	/// <summary>
	/// One column of the footprint strip: a rung of the ladder and what the prompt pays for it.
	/// </summary>
	/// <param name="Rung">The rung of the ladder the cell stands for.</param>
	/// <param name="Tokens">The estimated token count of that rung.</param>
	/// <param name="IsCurrent">Whether the addon resolves to this rung, so the cell is painted as the active one.</param>
	/// <param name="ToolTip">The hint that names the rung and says the number is an estimate.</param>
	/// <remarks>
	/// The icon denotes what is in the prompt, not the visibility setting: a rung says how much of the addon the
	/// model sees, and the same four glyphs describe an adaptive addon and a declared one.
	/// </remarks>
	public sealed record AddonFootprintCellViewModel(AddonPromptRung Rung, int Tokens, bool IsCurrent,
		LocaleKeyBase ToolTip, VisualIconKind? IconOverride = null)
	{
		/// <summary>
		/// Gets the glyph that stands for the rung, or the override a group cell supplies: a sum is not a rung, so
		/// it cannot borrow an eye.
		/// </summary>
		public VisualIconKind Icon => IconOverride ?? Rung switch
		{
			AddonPromptRung.Name => MaterialIconKind.EyeOutline,
			AddonPromptRung.Description => MaterialIconKind.Eye,
			AddonPromptRung.Body => MaterialIconKind.EyePlus,
			_ => MaterialIconKind.EyeOff
		};

		/// <summary>
		/// Gets the number of the cell, marked as an estimate.
		/// </summary>
		public string Text => $"≈{Tokens.ToString("N0", CultureInfo.CurrentCulture)}";
	}
}
