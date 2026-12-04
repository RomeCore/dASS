using Avalonia.Controls;

namespace LLMDesktopAssistant.LLM.MVVM.Messages
{
	/// <summary>
	/// The advisor band of a tool call: the recommendation, an analysis in progress or a failure.
	/// </summary>
	public partial class ToolAdvisorStrip : UserControl
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="ToolAdvisorStrip"/> class.
		/// </summary>
		public ToolAdvisorStrip()
		{
			InitializeComponent();
		}
	}
}
