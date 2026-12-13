using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.LLM.Services.Prompting;

namespace LLMDesktopAssistant.Prompting
{
	/// <summary>
	/// Resolves how much of an addon the prompt actually announces in a given prompt mode.
	/// </summary>
	/// <remarks>
	/// <see cref="AddonVisibility"/> mixes a declaration that resolves by mode (<see cref="AddonVisibility.Adaptive"/>)
	/// with the states the prompt can be in. This class is the one place that crosses that line, so the state
	/// providers and the addon cards cannot disagree about what a setting means.
	/// </remarks>
	public static class AddonPromptVisibility
	{
		/// <summary>
		/// Gets the visibility the prompt applies for a setting in a prompt mode. The result is never
		/// <see cref="AddonVisibility.Adaptive"/>: an adaptive addon is announced by name in a hybrid prompt and
		/// silent otherwise.
		/// </summary>
		/// <param name="visibility">The setting after the override chain and the fixed-addon rule.</param>
		/// <param name="promptMode">The prompt mode of the agent.</param>
		/// <returns>One of <see cref="AddonVisibility.Visible"/>, <see cref="AddonVisibility.NameAnnounced"/>
		/// or <see cref="AddonVisibility.Hidden"/>.</returns>
		public static AddonVisibility For(AddonVisibility visibility, PromptContextMode promptMode)
		{
			return visibility switch
			{
				AddonVisibility.Adaptive => promptMode is PromptContextMode.Hybrid
					? AddonVisibility.NameAnnounced
					: AddonVisibility.Hidden,
				AddonVisibility.NameAnnounced => AddonVisibility.NameAnnounced,
				AddonVisibility.Hidden => AddonVisibility.Hidden,
				_ => AddonVisibility.Visible
			};
		}
	}
}
