using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents.Memory;
using LLMDesktopAssistant.Agents.Settings;
using LLMDesktopAssistant.Agents.SubAgents;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Prompting.Context.AddonItems;
using LLMDesktopAssistant.Prompting.Skills;
using LLMDesktopAssistant.Tools;
using LLMDesktopAssistant.Utils.Language;

namespace LLMDesktopAssistant.Prompting.Footprints
{
	/// <summary>
	/// Estimates what one addon costs the system prompt, at each rung of the footprint ladder.
	/// </summary>
	/// <remarks>
	/// Every rung is the same fragment rendered on a modified item, so the number the card shows is the cost of
	/// the text the prompt pays for. The estimates are heuristics (see <see cref="HeuristicTokenizer"/>), which
	/// is why the surfaces label them as estimates and never mix them with the measured usage of a turn.
	/// </remarks>
	[ChatService(typeof(AddonFootprintService))]
	public class AddonFootprintService(
		AddonFragments fragments,
		AddonPromptItemFactory itemFactory)
	{
		/// <summary>
		/// Estimates the ladder of one skill.
		/// </summary>
		/// <param name="addon">The skill, with its declared fields.</param>
		/// <param name="injectionMode">The injection mode the prompt applies to the skill.</param>
		/// <returns>
		/// Four rungs. The body rung always renders the body, whether or not the mode injects it: it prices the body,
		/// and the mode only decides which rung the prompt currently pays for.
		/// </returns>
		public ImmutableList<AddonFootprintEntry> ForSkill(SkillInfo addon, SkillInjectionMode injectionMode)
		{
			var withoutBody = itemFactory.CreateSkill(addon, injectionMode);
			withoutBody.Body = null;
			withoutBody.IsActivated = false;

			// The body rung is a hypothetical, not the current state: it answers "what would the body cost" even when
			// the mode does not inject it. Whether it does is what the current rung says, not what this row says.
			var withBody = itemFactory.CreateSkill(addon, injectionMode);
			withBody.Body = addon.BodyGetter(addon);

			return
			[
				new AddonFootprintEntry(AddonPromptRung.Hidden, 0),
				new AddonFootprintEntry(AddonPromptRung.Name,
					HeuristicTokenizer.Estimate(fragments.RenderNameLine(addon.Name))),
				new AddonFootprintEntry(AddonPromptRung.Description,
					HeuristicTokenizer.Estimate(fragments.RenderSkill(withoutBody))),
				new AddonFootprintEntry(AddonPromptRung.Body,
					HeuristicTokenizer.Estimate(fragments.RenderSkill(withBody)))
			];
		}

		/// <summary>
		/// Estimates the ladder of one sub-agent.
		/// </summary>
		/// <param name="addon">The sub-agent.</param>
		/// <returns>Three rungs: a sub-agent has no body in the prompt, its instructions are loaded when it runs.</returns>
		public ImmutableList<AddonFootprintEntry> ForSubAgent(SubAgentInfo addon)
		{
			return
			[
				new AddonFootprintEntry(AddonPromptRung.Hidden, 0),
				new AddonFootprintEntry(AddonPromptRung.Name,
					HeuristicTokenizer.Estimate(fragments.RenderNameLine(addon.Name))),
				new AddonFootprintEntry(AddonPromptRung.Description,
					HeuristicTokenizer.Estimate(fragments.RenderSubAgent(itemFactory.CreateSubAgent(addon))))
			];
		}

		/// <summary>
		/// Estimates the ladder of one memory block.
		/// </summary>
		/// <param name="addon">The memory block.</param>
		/// <param name="mode">The access mode the prompt applies to the block.</param>
		/// <returns>Three rungs: a memory block is announced with its definition, and its usage contract is loaded when it runs.</returns>
		public ImmutableList<AddonFootprintEntry> ForMemoryBlock(MemoryBlockInfo addon, MemoryBlockAttachmentMode mode)
		{
			return
			[
				new AddonFootprintEntry(AddonPromptRung.Hidden, 0),
				new AddonFootprintEntry(AddonPromptRung.Name,
					HeuristicTokenizer.Estimate(fragments.RenderNameLine(addon.Name))),
				new AddonFootprintEntry(AddonPromptRung.Description,
					HeuristicTokenizer.Estimate(fragments.RenderMemoryBlock(itemFactory.CreateMemoryBlock(addon, mode))))
			];
		}

		/// <summary>
		/// Estimates the ladder of one tool.
		/// </summary>
		/// <param name="addon">The tool.</param>
		/// <returns>Three rungs: a tool is either its whole definition or a name, with nothing in between.</returns>
		public ImmutableList<AddonFootprintEntry> ForTool(ToolInfo addon)
		{
			return
			[
				new AddonFootprintEntry(AddonPromptRung.Hidden, 0),
				new AddonFootprintEntry(AddonPromptRung.Name,
					HeuristicTokenizer.Estimate(fragments.RenderNameLine(addon.Name))),
				new AddonFootprintEntry(AddonPromptRung.Body,
					HeuristicTokenizer.Estimate(fragments.RenderTool(itemFactory.CreateTool(addon))))
			];
		}

		/// <summary>
		/// Gets the rung an addon resolves to.
		/// </summary>
		/// <param name="resolvedVisibility">The visibility after <see cref="AddonPromptVisibility"/> - never adaptive.</param>
		/// <param name="visibleRung">The rung a visible addon of the kind pays for.</param>
		/// <returns>The rung the prompt pays for.</returns>
		/// <remarks>
		/// <paramref name="visibleRung"/> is per kind: the whole definition of a sub-agent or a tool, and for a skill
		/// whichever of its last two rungs the injection mode actually renders. The ladder itself is always complete,
		/// so the row a skill does not currently pay for still shows what it would cost.
		/// </remarks>
		public static AddonPromptRung CurrentRung(AddonVisibility resolvedVisibility, AddonPromptRung visibleRung)
		{
			return resolvedVisibility switch
			{
				AddonVisibility.Hidden => AddonPromptRung.Hidden,
				AddonVisibility.NameAnnounced => AddonPromptRung.Name,
				_ => visibleRung
			};
		}
	}
}
