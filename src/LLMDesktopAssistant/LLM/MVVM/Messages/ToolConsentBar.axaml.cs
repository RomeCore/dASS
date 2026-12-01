using Avalonia.Controls;

namespace LLMDesktopAssistant.LLM.MVVM.Messages
{
	/// <summary>
	/// The footer of a tool call: the decisions, the note for the model, the memorization, the behaviour chips
	/// and the inline argument editor.
	/// </summary>
	public partial class ToolConsentBar : UserControl
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="ToolConsentBar"/> class.
		/// </summary>
		public ToolConsentBar()
		{
			InitializeComponent();
		}
	}
}
