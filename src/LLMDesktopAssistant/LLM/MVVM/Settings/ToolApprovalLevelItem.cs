using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Tools;

namespace LLMDesktopAssistant.LLM.MVVM.Settings;

/// <summary>
/// Represents a ToolApprovalLevel value with a localized display name for use in ComboBox.
/// </summary>
public class ToolApprovalLevelItem
{
	/// <summary>
	/// The ToolApprovalLevel value.
	/// </summary>
	public ToolApprovalLevel? Value { get; }

	/// <summary>
	/// The reactive display name; the item is cached for the lifetime of the app, so a plain string would
	/// freeze the language it was created in.
	/// </summary>
	public LocaleKeyBase DisplayName { get; }

	public ToolApprovalLevelItem(ToolApprovalLevel? value)
	{
		Value = value;
		DisplayName = Locale.GetKey($"settings.tool.approval_level.{(value?.ToString().ToLowerInvariant() ?? "default")}");
	}

	/// <summary>
	/// Gets all ToolApprovalLevel values with localized display names, but with default value as <see langword="null"/>.
	/// </summary>
	public static ImmutableList<ToolApprovalLevelItem> AllWithDefault { get; } =
		Enum.GetValues<ToolApprovalLevel>()
			.Select(v => (ToolApprovalLevel?)v)
			.Prepend(null)
			.Select(v => new ToolApprovalLevelItem(v))
			.ToImmutableList();

	/// <summary>
	/// Gets all ToolApprovalLevel values with localized display names.
	/// </summary>
	public static ImmutableList<ToolApprovalLevelItem> All { get; } =
		Enum.GetValues<ToolApprovalLevel>()
			.Select(v => new ToolApprovalLevelItem(v))
			.ToImmutableList();
}
