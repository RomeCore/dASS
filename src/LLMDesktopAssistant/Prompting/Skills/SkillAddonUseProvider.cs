using LLMDesktopAssistant.Addons.Use;
using System.Text.Json.Nodes;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Agents.Tasks;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Tools.Implementations.Addons;
using Material.Icons;

namespace LLMDesktopAssistant.Prompting.Skills
{
	/// <summary>
	/// The <c>addon-use</c> provider for skills: loads the skill body.
	/// </summary>
	[Service(typeof(IAddonUseProvider))]
	public class SkillAddonUseProvider : IAddonUseProvider
	{
		/// <inheritdoc/>
		public AddonKind Kind => AddonKind.Skill;

		/// <inheritdoc/>
		public IEnumerable<AddonUseCandidate> GetCandidates(AddonUseContext context)
		{
			if (context.IsTask)
			{
				return context.TaskSkills.Select(skill => new AddonUseCandidate
				{
					Provider = this,
					Name = skill.Name,
					Value = skill
				});
			}

			var collector = context.ToolContext.Services.GetService<IAddonSetCollector<SkillInfo>>();
			if (collector is null)
				return [];

			var skills = context.Agent is not null
				? collector.GetAddonsForAgent(context.Agent)
				: collector.GetAvailableAddons();
			return skills.Select(skill => new AddonUseCandidate
			{
				Provider = this,
				Name = skill.Name,
				Aliases = skill.Aliases,
				Value = skill
			});
		}

		/// <inheritdoc/>
		public async Task<AddonUseOutcome> UseAsync(AddonUseContext context, AddonUseCandidate candidate,
			CancellationToken cancellationToken = default)
		{
			string name;
			string? body;
			string? homeDirectory;

			switch (candidate.Value)
			{
				case SkillInfo skill:
					name = skill.Name;
					body = skill.BodyGetter(skill);
					homeDirectory = skill.HomeDirectory;
					break;

				case AgentSkill agentSkill:
					name = agentSkill.Name;
					body = await agentSkill.GetBodyAsync(cancellationToken);
					homeDirectory = agentSkill.HomeDirectory;
					break;

				default:
					return new AddonUseOutcome
					{
						Success = false,
						Content = $"Unsupported skill candidate: {candidate.Value.GetType().Name}.",
						UseMarkdown = true
					};
			}

			return new AddonUseOutcome
			{
				Success = true,
				Content = AddonUseContent.Build(body, "skill", homeDirectory),
				Icon = MaterialIconKind.Cards,
				StatusTitle = $"**{name}**",
				UseMarkdown = true
			};
		}
	}
}
