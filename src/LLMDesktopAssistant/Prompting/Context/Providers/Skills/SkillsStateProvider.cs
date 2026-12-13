using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Services.Prompting;
using LLMDesktopAssistant.Prompting.Skills;

namespace LLMDesktopAssistant.Prompting.Context.Providers.Skills
{
	/// <summary>
	/// Captures the skills section state by collecting the skills of the agent: the fully visible ones and
	/// the names of the announced ones.
	/// </summary>
	[ChatService(typeof(IPromptSectionStateProvider<SkillsSectionState>))]
	public class SkillsStateProvider(
		IAddonSetCollector<SkillInfo> skillsetBuilder
		) : IPromptSectionStateProvider<SkillsSectionState>
	{
		/// <inheritdoc/>
		public Task<SkillsSectionState?> CaptureStateAsync(ChatAgentDescriptor agent,
			CancellationToken cancellationToken = default)
		{
			var items = new List<SkillItem>();
			var hiddenNames = new List<string>();

			// An adaptive addon has no discovery channel outside a hybrid prompt, so it stays silent there.
			bool announceAdaptive = agent.Context.PromptMode == PromptContextMode.Hybrid;

			foreach (var skill in skillsetBuilder.GetAddonsForAgent(agent))
			{
				switch (skill.Visibility ?? AddonVisibility.Visible)
				{
					case AddonVisibility.Visible:
						items.Add(new SkillItem
						{
							Name = skill.Name,
							Description = skill.Description,
							Path = skill.Path,
							Body = skill.InjectionMode is SkillInjectionMode.Default ? null : skill.BodyGetter(skill),
							IsActivated = skill.InjectionMode is SkillInjectionMode.FullActivated
						});
						break;

					case AddonVisibility.NameAnnounced:
						hiddenNames.Add(skill.Name);
						break;

					case AddonVisibility.Adaptive when announceAdaptive:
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
