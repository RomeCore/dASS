using System.Globalization;
using Avalonia.Media;
using LLMDesktopAssistant.LLM.Services.Prompting;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.LLM.MVVM.PromptAudit
{
	/// <summary>
	/// One row of the prompt audit table: a section, its total, and the split behind that total.
	/// </summary>
	/// <remarks>
	/// The numbers are spelled once, when the row is built, exactly as the footprint strip spells them: the table is
	/// an estimate and every figure says so. The name stays a locale key, so a language change re-reads it.
	/// </remarks>
	public sealed class PromptAuditRowViewModel
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="PromptAuditRowViewModel"/> class.
		/// </summary>
		/// <param name="row">The audit row to show.</param>
		/// <param name="total">The report total the row's share is taken from.</param>
		public PromptAuditRowViewModel(PromptAuditRow row, Color color, int total)
		{
			IsFailed = row.Failed;
			IsTotalVisible = !row.Failed;
			IsSplitVisible = !row.Failed && row.HasSplit;
			Name = row.Name;
			Fill = new SolidColorBrush(color);
			TotalText = Spell(row.Footprint.Total);
			PercentText = Percent(row.Footprint.Total, total);
			ItemsText = Spell(row.Footprint.Items);
			NamesText = Spell(row.Footprint.Names);
			ScaffoldingText = Spell(row.Footprint.Scaffolding);
		}

		/// <summary>
		/// Gets the localized name of the section.
		/// </summary>
		public LocaleKeyBase Name { get; }

		/// <summary>
		/// Gets the color to fill the row with.
		/// </summary>
		public IBrush Fill { get; }

		/// <summary>
		/// Gets the estimate of the whole section, marked as an estimate.
		/// </summary>
		public string TotalText { get; }

		/// <summary>
		/// Gets the share of the report total this section accounts for.
		/// </summary>
		public string PercentText { get; }

		/// <summary>
		/// Gets the estimate of the item renders of the section.
		/// </summary>
		public string ItemsText { get; }

		/// <summary>
		/// Gets the estimate of the announced name lines of the section.
		/// </summary>
		public string NamesText { get; }

		/// <summary>
		/// Gets the estimate of the text that belongs to no addon.
		/// </summary>
		public string ScaffoldingText { get; }

		/// <summary>
		/// Gets a value indicating whether the split columns say anything: a section without addons would show zeros.
		/// </summary>
		public bool IsSplitVisible { get; }

		/// <summary>
		/// Gets a value indicating whether the row carries a total.
		/// </summary>
		public bool IsTotalVisible { get; }

		/// <summary>
		/// Gets a value indicating whether the section failed to answer, so it carries no numbers.
		/// </summary>
		public bool IsFailed { get; }

		/// <summary>
		/// Gets the label a failed section shows instead of its numbers.
		/// </summary>
		public LocaleKeyBase FailedText => Locale.GetKey("prompt.audit.row.failed");

		private static string Spell(int tokens) =>
			$"≈{tokens.ToString("N0", CultureInfo.CurrentCulture)}";

		private static string Percent(int tokens, int total) => total > 0
			? $"{(tokens * 100d / total).ToString("0.00", CultureInfo.CurrentCulture)}%"
			: "0%";
	}
}
