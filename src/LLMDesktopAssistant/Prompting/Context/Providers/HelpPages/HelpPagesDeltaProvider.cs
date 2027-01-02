using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Services.Prompting;

namespace LLMDesktopAssistant.Prompting.Context.Providers.HelpPages
{
	/// <summary>
	/// Delta provider of the help pages section: diffs the current page paths against the known ones
	/// (the anchor state with the already issued deltas applied) and reports the appearing section,
	/// the added paths and the removed ones.
	/// </summary>
	[ChatService(typeof(IPromptSectionDeltaProvider<HelpPagesSectionState, HelpPagesSectionDelta>))]
	public class HelpPagesDeltaProvider(
		IPromptSectionStateProvider<HelpPagesSectionState> stateProvider
	) : IPromptSectionDeltaProvider<HelpPagesSectionState, HelpPagesSectionDelta>
	{
		/// <inheritdoc/>
		public async Task<HelpPagesSectionDelta?> CalculateDeltaAsync(HelpPagesSectionState? anchorState,
			IEnumerable<HelpPagesSectionDelta> existingDeltas, PromptContextExecutionContext context,
			CancellationToken cancellationToken = default)
		{
			var currentState = await stateProvider.CaptureStateAsync(context.Context.Agent, cancellationToken);
			if (currentState is null)
				return null;

			var deltas = existingDeltas.ToList();

			// The section itself can be enabled after the anchor was created: the anchor then has
			// no state for it, so the whole list has to be announced at once.
			if (anchorState is null && !deltas.Any(delta => delta.Appeared))
			{
				return new HelpPagesSectionDelta
				{
					Appeared = true,
					Items = [.. currentState.Pages]
				};
			}

			var knownPages = anchorState is null
				? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
				: new HashSet<string>(anchorState.Pages, StringComparer.OrdinalIgnoreCase);

			foreach (var delta in deltas)
				Apply(delta, knownPages);

			var added = currentState.Pages
				.Where(page => !knownPages.Contains(page))
				.ToList();
			var removed = knownPages
				.Where(page => !currentState.Pages.Contains(page, StringComparer.OrdinalIgnoreCase))
				.OrderBy(page => page, StringComparer.OrdinalIgnoreCase)
				.ToList();

			if (added.Count == 0 && removed.Count == 0)
				return null;

			return new HelpPagesSectionDelta
			{
				Added = added,
				Removed = removed
			};
		}

		/// <summary>
		/// Applies an already issued delta to the known state, so that consecutive deltas of the same
		/// anchor are computed against the newest known state instead of the frozen anchor state.
		/// </summary>
		private static void Apply(HelpPagesSectionDelta delta, HashSet<string> knownPages)
		{
			if (delta.Appeared)
			{
				knownPages.Clear();
				knownPages.UnionWith(delta.Items);
				return;
			}

			foreach (var removed in delta.Removed)
				knownPages.Remove(removed);
			knownPages.UnionWith(delta.Added);
		}
	}
}
