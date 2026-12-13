using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.Controls.Dialogs;
using LLMDesktopAssistant.LLM.Services.Prompting;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Prompting.Context;

namespace LLMDesktopAssistant.LLM.MVVM.PromptAudit
{
	/// <summary>
	/// The dialog behind the anchor button of a message: what this anchor costs, section by section.
	/// </summary>
	/// <remarks>
	/// The numbers come from <see cref="PromptAuditService.BuildForAnchor"/>, the same engine the settings preview
	/// uses, so the stored text stays the text and a re-render that disagrees with it is announced here exactly as it
	/// is announced there.
	/// </remarks>
	[ViewModelFor(typeof(PromptAnchorFootprintDialogView))]
	public sealed class PromptAnchorFootprintDialogViewModel : ViewModelBase
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="PromptAnchorFootprintDialogViewModel"/> class.
		/// </summary>
		/// <param name="anchor">The anchor carried by the message.</param>
		/// <param name="agent">The agent the anchor belongs to, or <see langword="null"/> when it is gone.</param>
		/// <param name="audit">The accounting engine.</param>
		public PromptAnchorFootprintDialogViewModel(PromptStateAnchorMessageData anchor, ChatAgentDescriptor? agent,
			PromptAuditService audit)
		{
			Title = Locale.GetFormattedKey("prompt.audit.dialog.anchor",
				anchor.Id.ToString("N0", CultureInfo.CurrentCulture));
			Report.Apply(audit.BuildForAnchor(agent, anchor));
			CloseCommand = new RelayCommand(() => DialogManager.CloseDialog());
		}

		/// <summary>
		/// Gets the title of the dialog.
		/// </summary>
		public LocaleKeyBase Title { get; }

		/// <summary>
		/// Gets the report shown in the dialog.
		/// </summary>
		public PromptAuditReportViewModel Report { get; } = new();

		/// <summary>
		/// Gets the command that closes the dialog.
		/// </summary>
		public ICommand CloseCommand { get; }
	}
}
