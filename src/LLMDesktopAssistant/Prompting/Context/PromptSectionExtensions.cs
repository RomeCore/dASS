using System.Text;
using LLMDesktopAssistant.Agents;
using Serilog;

namespace LLMDesktopAssistant.Prompting.Context
{
	/// <summary>
	/// Merge rules for prompt sections: provider filtering, ordering, state capture and header rendering.
	/// </summary>
	public static class PromptSectionExtensions
	{
		/// <summary>
		/// Filters sections to only include those that are anchored.
		/// </summary>
		public static IEnumerable<IPromptAnchoredSectionProvider> Anchored(this IEnumerable<IPromptContextProvider> sections)
			=> sections.OfType<IPromptAnchoredSectionProvider>();

		/// <summary>
		/// Filters sections to only include those that are supersede.
		/// </summary>
		public static IEnumerable<IPromptSupersedeContextProvider> Supersede(this IEnumerable<IPromptContextProvider> sections)
			=> sections.OfType<IPromptSupersedeContextProvider>();

		/// <summary>
		/// Filters sections to only include those that are live-tail.
		/// </summary>
		public static IEnumerable<IPromptLiveTailContextProvider> LiveTails(this IEnumerable<IPromptContextProvider> sections)
			=> sections.OfType<IPromptLiveTailContextProvider>();

		/// <summary>
		/// Captures the state of every section for the given agent (in section order).
		/// The discriminator of the section is stamped onto the captured state, so that the state
		/// can be matched back to its section later (header rendering and anchor rebaselining).
		/// </summary>
		public static async Task<IReadOnlyList<PromptSectionStateBase>> CaptureStatesAsync(
			this IEnumerable<IPromptAnchoredSectionProvider> sections, ChatAgentDescriptor agent,
			CancellationToken cancellationToken = default)
		{
			List<PromptSectionStateBase> result = [];

			foreach (var section in sections)
			{
				var state = await section.CaptureStateAsync(agent, cancellationToken);
				if (state == null)
					continue;

				state.Discriminator = section.Discriminator;
				result.Add(state);
			}

			return result;
		}

		/// <summary>
		/// Renders the merged system prompt header from the captured states.
		/// </summary>
		public static SystemPromptSnapshot RenderHeader(this IEnumerable<IPromptAnchoredSectionProvider> sections,
			IReadOnlyList<PromptSectionStateBase> states)
		{
			List<SystemPromptSnapshot> fragments = [];

			foreach (var section in sections)
			{
				var state = states.FirstOrDefault(s => s.Discriminator == section.Discriminator);
				if (state == null)
				{
					Log.Debug("No captured state for prompt section {Section} (expected discriminator {Discriminator}).",
						section.GetType().Name, section.Discriminator);
					continue;
				}

				fragments.Add(section.RenderState(state));
			}

			return MergeHeader(fragments);
		}

		/// <summary>
		/// Merges the rendered sections into the header the model receives: non-empty text fragments are joined with a
		/// single newline, tools are concatenated and sorted by name.
		/// </summary>
		/// <param name="fragments">The renders of the sections, in the order they appear in the prompt.</param>
		/// <returns>The merged header.</returns>
		/// <remarks>
		/// This is the only owner of the merge rule: the composer and the token audit both go through it, so a preview
		/// cannot show a prompt the composer would build differently.
		/// </remarks>
		public static SystemPromptSnapshot MergeHeader(IEnumerable<SystemPromptSnapshot> fragments)
		{
			var sb = new StringBuilder();
			var tools = new List<SerializableToolDefinition>();

			foreach (var snapshot in fragments)
			{
				if (!string.IsNullOrWhiteSpace(snapshot.Text))
					sb.Append(snapshot.Text).Append('\n');
				if (snapshot.Tools.Count > 0)
					tools.AddRange(snapshot.Tools);
			}

			while (sb.Length > 0 && char.IsWhiteSpace(sb[^1]))
				sb.Length--;

			return new SystemPromptSnapshot
			{
				Text = sb.ToString(),
				Tools = [.. tools.OrderBy(t => t.Name, StringComparer.Ordinal)]
			};
		}

		/// <summary>
		/// Captures and renders the merged system prompt header for the given agent.
		/// </summary>
		public static async Task<SystemPromptSnapshot> RenderHeaderAsync(
			this IEnumerable<IPromptAnchoredSectionProvider> sections, ChatAgentDescriptor agent,
			CancellationToken cancellationToken = default)
			=> sections.RenderHeader(await sections.CaptureStatesAsync(agent, cancellationToken));
	}
}
