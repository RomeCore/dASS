using Avalonia;
using Avalonia.Controls;

namespace LLMDesktopAssistant.Addons.MVVM;

public partial class AddonListView : UserControl
{
	public static readonly StyledProperty<object?> RightSearchContentProperty =
		AvaloniaProperty.Register<AddonListView, object?>(nameof(RightSearchContent), defaultValue: null);

	/// <summary>
	/// Gets or sets the content shown in the search area on the right side of the view.
	/// </summary>
	public object? RightSearchContent
	{
		get => GetValue(RightSearchContentProperty);
		set => SetValue(RightSearchContentProperty, value);
	}

	public AddonListView()
	{
		InitializeComponent();
	}
}
