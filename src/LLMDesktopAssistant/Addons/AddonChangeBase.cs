using LLMDesktopAssistant.StructuredValues.Reactive;

namespace LLMDesktopAssistant.Addons
{
	public class AddonChangeBase : NotifyPropertyChanged
	{
		public bool? Enabled
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// Gets or sets the visibility override of the addon in the set it belongs to.
		/// </summary>
		public AddonVisibility? Visibility
		{
			get;
			set => SetProperty(ref field, value);
		}

		public ReactiveNodeValue? Parameters
		{
			get;
			set => SetProperty(ref field, value);
		}
	}
}
