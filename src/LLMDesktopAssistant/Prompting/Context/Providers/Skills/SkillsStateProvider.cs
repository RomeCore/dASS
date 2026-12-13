using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Prompting.Context.AddonItems;
using LLMDesktopAssistant.Prompting.Skills;

namespace LLMDesktopAssistant.Prompting.Context.Providers.Skills
{
	/// <summary>
	/// Captures the skills section state by collecting the skills of the agent: the fully visible ones and
	/// the names of the announced ones.
	/// </summary>
	[ChatService(typeof(IPromptSectionStateProvider<SkillsSectionState>))]
	public class SkillsStateProvider(
		IAddonSetCollector<SkillInfo> skillsetBuilder,
		AddonPromptItemFactory itemFactory
		) : IPromptSectionStateProvider<SkillsSectionState>
	{
		/// <inheritdoc/>
		public Task<SkillsSectionState?> CaptureStateAsync(ChatAgentDescriptor agent,
			CancellationToken cancellationToken = default)
		{
			var items = new List<SkillItem>();
			var hiddenNames = new List<string>();

			foreach (var skill in skillsetBuilder.GetAddonsForAgent(agent))
			{
				switch (AddonPromptVisibility.For(skill.Visibility ?? AddonVisibility.Visible, agent.Context.PromptMode))
				{
					case AddonVisibility.Visible:
						items.Add(itemFactory.CreateSkill(skill, skill.InjectionMode));
						break;

					case AddonVisibility.NameAnnounced:
						hiddenNames.Add(skill.Name);
						break;
				}
			}

			return Task.FromResult<SkillsSectionState?>(new SkillsSectionState
			{
				Items = [.. items.OrderBy(s => s.Name, StringComparer.Ordinal)],
				HiddenNames = [.. hiddenNames.OrderBy(n => n, StringComparer.Ordinal)]
			});
		}
	}
}
