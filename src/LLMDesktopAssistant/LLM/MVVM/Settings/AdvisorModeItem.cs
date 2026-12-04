using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Tools.Execution.Domain;

namespace LLMDesktopAssistant.LLM.MVVM.Settings
{
	/// <summary>
	/// One entry of the advisor mode combo: a mode with its localized label, where
	/// <see langword="null"/> stands for "use the toolset default".
	/// </summary>
	public class AdvisorModeItem
	{
		/// <summary>
		/// The mode value, or <see langword="null"/> for the inherited one.
		/// </summary>
		public AdvisorMode? Value { get; }

		/// <summary>
		/// The localized display name. A key, not a string, so the combo re-localizes on a locale change.
		/// </summary>
		public LocaleKeyBase DisplayName { get; }

		/// <summary>
		/// Initializes a new instance of the <see cref="AdvisorModeItem"/> class.
		/// </summary>
		/// <param name="value">The mode value, or <see langword="null"/>.</param>
		public AdvisorModeItem(AdvisorMode? value)
		{
			Value = value;
			DisplayName = Locale.GetKey($"tool.advisor.mode.{(value?.ToString().ToLower() ?? "default")}");
		}

		/// <summary>
		/// Gets every mode with a "default" entry in front, for the per-tool combo.
		/// </summary>
		public static ImmutableList<AdvisorModeItem> AllWithDefault { get; } =
			Enum.GetValues<AdvisorMode>()
				.Select(v => (AdvisorMode?)v)
				.Prepend(null)
				.Select(v => new AdvisorModeItem(v))
				.ToImmutableList();

		/// <summary>
		/// Gets every mode, for the toolset combo that has no default to inherit.
		/// </summary>
		public static ImmutableList<AdvisorModeItem> All { get; } =
			Enum.GetValues<AdvisorMode>()
				.Select(v => new AdvisorModeItem(v))
				.ToImmutableList();
	}
}
