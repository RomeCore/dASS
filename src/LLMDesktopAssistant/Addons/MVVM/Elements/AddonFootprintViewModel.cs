using System.Globalization;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Prompting.Footprints;
using Material.Icons;

namespace LLMDesktopAssistant.Addons.MVVM.Elements
{
	/// <summary>
	/// The footprint strip of an addon card: the cost of the addon at each rung of its ladder, with the rung the
	/// prompt pays for painted as the active one.
	/// </summary>
	/// <remarks>
	/// The numbers are a function of the addon, its overrides, the set defaults and the prompt mode, all read
	/// through the delegates this view model is built with, so a refresh after any of them changed is the only
	/// way it can go stale. A card without an agent (a chat-level catalogue) has no rung to highlight: it shows the
	/// ladder and nothing else.
	/// </remarks>
	[ViewModelFor(typeof(AddonFootprintView))]
	public sealed class AddonFootprintViewModel : NotifyPropertyChanged
	{
		private readonly Func<ImmutableList<AddonFootprintEntry>> _ladder;
		private readonly Func<ImmutableList<AddonFootprintEntry>, AddonPromptRung?> _current;
		private readonly bool _isGroup;

		/// <summary>
		/// Initializes a new instance of the <see cref="AddonFootprintViewModel"/> class.
		/// </summary>
		/// <param name="ladder">Produces the ladder of the addon, as the footprint service answers it.</param>
		/// <param name="current">Substitutes the rung the addon resolves to, or <see langword="null"/> in a catalogue.</param>
		/// <param name="isGroup">Whether the strip is the single summed number of a group card.</param>
		public AddonFootprintViewModel(
			Func<ImmutableList<AddonFootprintEntry>> ladder,
			Func<ImmutableList<AddonFootprintEntry>, AddonPromptRung?> current,
			bool isGroup = false)
		{
			_ladder = ladder;
			_current = current;
			_isGroup = isGroup;

			Refresh();
		}

		/// <summary>
		/// Gets the columns of the strip.
		/// </summary>
		public ImmutableList<AddonFootprintCellViewModel> Cells
		{
			get;
			private set => SetProperty(ref field, value);
		} = [];

		/// <summary>
		/// Gets a value indicating whether the strip has anything to show.
		/// </summary>
		public bool IsVisible => Cells.Count > 0;

		/// <summary>
		/// Gets the estimated cost of the rung the addon resolves to, or zero when nothing resolves.
		/// </summary>
		public int CurrentTokens
		{
			get;
			private set => SetProperty(ref field, value);
		}

		/// <summary>
		/// Re-reads the ladder and the current rung. Called whenever an input of the numbers changed.
		/// </summary>
		public void Refresh()
		{
			var ladder = _ladder();
			var current = _current(ladder);

			CurrentTokens = current is { } rung
				? ladder.FirstOrDefault(entry => entry.Rung == rung)?.Tokens ?? 0
				: 0;

			Cells =
			[
				.. ladder.Select(entry => new AddonFootprintCellViewModel(
					entry.Rung,
					entry.Tokens,
					_isGroup || entry.Rung == current,
					// Formatted lazily and re-read on a locale change, and the number is spelled the way the cell spells it:
					// one count, one spelling.
					Locale.GetFormattedKey(_isGroup
						? "card.footprint.group"
						: $"card.footprint.rung.{entry.Rung.ToString().ToLowerInvariant()}",
						entry.Tokens.ToString("N0", CultureInfo.CurrentCulture)),
					_isGroup ? MaterialIconKind.Sigma : null))
			];

			RaisePropertyChanged(nameof(IsVisible));
		}
	}
}
