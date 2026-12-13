using LLMDesktopAssistant.Settings;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Addons
{
	public class AddonSetConfigurationBase<TChange> : SettingsObject
		where TChange : AddonChangeBase
	{
		public bool EnabledByDefault
		{
			get;
			set => SetProperty(ref field, value);
		} = true;

		/// <summary>
		/// Gets or sets the visibility every addon of the set resolves to when neither the addon nor its
		/// change entry declares one.
		/// </summary>
		public AddonVisibility VisibilityByDefault
		{
			get;
			set => SetProperty(ref field, value);
		} = AddonVisibility.Visible;

		public ObservableDictionary<string, TChange> Changes
		{
			get => field ??= [];
			set => (field ??= []).Reset(value);
		}
	}
}
