using System.Globalization;
using Avalonia.Media;
using LLMDesktopAssistant.Controls.Charts;
using LLMDesktopAssistant.LLM.Services.Prompting;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.LLM.MVVM.PromptAudit
{
	/// <summary>
	/// The prompt audit as a surface shows it: the pie, the section table and the one total.
	/// </summary>
	/// <remarks>
	/// One projection for every host: the settings preview and the anchor dialog ask the same question of the same
	/// report, so they share this view model and its view; the host only decides when to recompute and what its own
	/// chrome looks like.
	/// </remarks>
	public sealed class PromptAuditReportViewModel : NotifyPropertyChanged
	{
		/// <summary>
		/// Gets the prompt text itself.
		/// </summary>
		public string Text
		{
			get;
			private set => SetProperty(ref field, value);
		} = string.Empty;

		/// <summary>
		/// Gets the rows of the section table.
		/// </summary>
		public RangeObservableCollection<PromptAuditRowViewModel> Rows { get; } = [];

		/// <summary>
		/// Gets the slices of the pie, one per section that costs anything.
		/// </summary>
		public ImmutableList<PieChartItem> PieItems
		{
			get;
			private set => SetProperty(ref field, value);
		} = [];

		/// <summary>
		/// Gets the line that says where the text came from and what it means.
		/// </summary>
		public LocaleKeyBase StatusText
		{
			get;
			private set => SetProperty(ref field, value);
		} = Locale.GetKey("prompt.audit.status.live");

		/// <summary>
		/// Gets the total, marked as an estimate, as the one number of the report.
		/// </summary>
		public LocaleKeyBase TotalText
		{
			get;
			private set => SetProperty(ref field, value);
		} = Locale.GetFormattedKey("prompt.audit.total", "0");

		/// <summary>
		/// Gets a value indicating whether the report has any text at all.
		/// </summary>
		public bool HasText => !string.IsNullOrWhiteSpace(Text);

		/// <summary>
		/// Gets a value indicating whether the pie has anything to show.
		/// </summary>
		public bool HasPie => PieItems.Count > 0;

		/// <summary>
		/// Shows one report.
		/// </summary>
		/// <param name="report">The report to show.</param>
		public void Apply(PromptAuditReport report)
		{
			var colors = PieChartPalette.Generate(report.Rows.Count);
			Text = report.Text;
			Rows.Reset(report.Rows.Select((row, i) => new PromptAuditRowViewModel(row, colors[i], report.Total)));
			StatusText = Locale.GetKey(GetStatusKey(report.Status));
			TotalText = Locale.GetFormattedKey("prompt.audit.total", Number(report.Total));

			PieItems =
			[
				.. report.Rows
					.Select((row, i) => (row, color: colors[i]))
					.Where(i => i.row.Footprint.Total > 0)
					.Select(i => new PieChartItem
					{
						Amount = i.row.Footprint.Total,
						Label = i.row.Name,
						Fill = new SolidColorBrush(i.color),
						Value = $"{Spell(i.row.Footprint.Total)} · {Share(i.row.Footprint.Total, report.Total)}",
						ToolTip = i.row.Name
					})
			];

			RaisePropertyChanged(nameof(HasText));
			RaisePropertyChanged(nameof(HasPie));
		}

		private static string GetStatusKey(PromptAuditStatus status) => status switch
		{
			PromptAuditStatus.Static => "prompt.audit.status.static",
			PromptAuditStatus.SnapshotMissing => "prompt.audit.status.snapshot_missing",
			PromptAuditStatus.Anchor => "prompt.audit.status.anchor",
			PromptAuditStatus.AnchorPending => "prompt.audit.status.anchor_pending",
			_ => "prompt.audit.status.live"
		};

		private static string Number(int value) => value.ToString("N0", CultureInfo.CurrentCulture);

		private static string Spell(int tokens) => $"≈{Number(tokens)}";

		private static string Share(int tokens, int total) => total <= 0
			? "0%"
			: $"{(tokens * 100d / total).ToString("0.00", CultureInfo.CurrentCulture)}%";
	}
}
