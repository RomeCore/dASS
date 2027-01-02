using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json.Nodes;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.Search;
using LLMDesktopAssistant.LLM.Services.Agents;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Tools.Execution.Contexts;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Support;
using Material.Icons;

namespace LLMDesktopAssistant.Tools.Implementations.Addons
{
	/// <summary>
	/// The addon tools ('addon-search', 'addon-list_available' and 'addon-info') that search, list and
	/// inspect the addons available to the calling agent (skills, sub-agents, tools, prompt contexts, Lua scripts and slash commands)
	/// through the per-kind <see cref="IAddonAgenticSearchProvider"/> instances.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Hidden addons are included: they are intentionally excluded from the agent prompt and toolset
	/// (see <c>ChatExecutionService</c> and <c>ChatPromptBuilder</c>), exactly as
	/// <c>AddonChangedBase.Visibility</c> documents it, so the addon tools are the only way to discover them.
	/// Disabled addons are not returned by the collectors and therefore are not searchable.
	/// </para>
	/// <para>
	/// Every provider renders its own body (tools render the argument schema, skills render the loading
	/// hint, etc.), while the group header ('Title - UsageHint') is rendered by the tools themselves.
	/// </para>
	/// <para>
	/// The valid 'kinds' filter values are the <see cref="IAddonTypeDescriptor.Type"/> strings of the
	/// descriptors that have a provider: nothing is hardcoded, the argument schemas and the error
	/// messages stay in sync with the registered addon types automatically. A new addon type with a
	/// provider becomes available to all three tools without touching this module.
	/// </para>
	/// </remarks>
	[ToolModule]
	public class AddonToolModule : ToolModule
	{
		private const int DefaultMaxResults = 5;
		private const int MaxResultsLimit = 25;

		private readonly IAgentManagementService _agentManager;
		private readonly List<IAddonAgenticSearchProvider> _providers;
		private readonly Dictionary<string, AddonKind> _kindByType;

		/// <summary>
		/// Initializes a new instance of the <see cref="AddonToolModule"/> class.
		/// </summary>
		public AddonToolModule(IAgentManagementService agentManager,
			IEnumerable<IAddonAgenticSearchProvider> providers,
			IEnumerable<IAddonTypeDescriptor> addonTypeDescriptors)
		{
			_agentManager = agentManager;
			_providers = [.. providers.OrderBy(provider => (int)provider.Kind)];

			var kindByType = new Dictionary<string, AddonKind>(StringComparer.OrdinalIgnoreCase);

			// The filter values are the addon type strings (for example, 'skills', 'agents' or
			// 'scripts/lua') of the descriptors that have a provider - the same source
			// the addon system itself uses.
			foreach (var provider in _providers)
			{
				foreach (var descriptor in addonTypeDescriptors
					.Where(descriptor => descriptor.Kind == provider.Kind)
					.OrderBy(descriptor => descriptor.Type, StringComparer.OrdinalIgnoreCase))
				{
					kindByType.TryAdd(NormalizeType(descriptor.Type), descriptor.Kind);
				}
			}

			_kindByType = kindByType;

			AddTool(new ToolInitializationInfo
			{
				Executor = SearchAddons,
				IsFixed = true,
				Name = "addon-search",
				Description = "Searches the addons available to you (skills, sub-agents, tools, etc.) " +
					"by a free-form query over their names, tags and descriptions. Hidden addons are included.",
				NameKey = Locale.GetKey("tool.name.addon-search"),
				DescriptionKey = Locale.GetKey("tool.description.addon-search"),
				CategoryKey = Locale.GetKey("tool.category.addons"),
				CategoryIcon = MaterialIconKind.Puzzle,
				DefaultExpectedBehaviour = ToolBehaviour.None,
				ModifyArgumentSchema = ModifyArgumentSchema
			});

			AddTool(new ToolInitializationInfo
			{
				Executor = ListAvailableAddons,
				IsFixed = true,
				Name = "addon-list_available",
				Description = "Lists the names of every addon available to you (skills, sub-agents, tools, etc.), grouped by kind. Hidden addons are included.",
				NameKey = Locale.GetKey("tool.name.addon-list_available"),
				DescriptionKey = Locale.GetKey("tool.description.addon-list_available"),
				CategoryKey = Locale.GetKey("tool.category.addons"),
				CategoryIcon = MaterialIconKind.Puzzle,
				DefaultExpectedBehaviour = ToolBehaviour.None,
				ModifyArgumentSchema = ModifyArgumentSchema
			});

			AddTool(new ToolInitializationInfo
			{
				Executor = GetAddonInfo,
				IsFixed = true,
				Name = "addon-info",
				Description = "Shows the detailed information about a single addon available to you, " +
					"looked up by its exact name. Hidden addons are included. Also diagnoses an addon by name: " +
					"reports explicitly when the addon is absent from the addon set, has a fatal diagnostic or is " +
					"disabled for the agent, and always shows the diagnostics the addon carries.",
				NameKey = Locale.GetKey("tool.name.addon-info"),
				DescriptionKey = Locale.GetKey("tool.description.addon-info"),
				CategoryKey = Locale.GetKey("tool.category.addons"),
				CategoryIcon = MaterialIconKind.Puzzle,
				DefaultExpectedBehaviour = ToolBehaviour.None
			});
		}

		private ToolExecutionResult SearchAddons(
			[Description("The free-form search query, for example 'code review' or 'postgres migrations'.")]
			[MainArgument]
			string query,
			IToolExecutionContext ctx,
			[Description("Optional filters by addon type. Omit the parameter to use all available kinds.")]
			string[]? kinds = null,
			[Description("The maximum number of matches per addon kind.")]
			[Range(1, MaxResultsLimit)]
			int maxResults = DefaultMaxResults,
			[Description("Include the detailed representation of every match (tags, source pack, paths, tool argument schemas).")]
			bool detailed = false)
		{
			if (string.IsNullOrWhiteSpace(query))
				return CreateError(ctx.Call, "The search query must not be empty.");

			var kindsError = TryParseKinds(kinds, out var kindsFilter, out var allKinds);
			if (kindsError is not null)
				return CreateError(ctx.Call, kindsError);

			maxResults = Math.Clamp(maxResults <= 0 ? DefaultMaxResults : maxResults, 1, MaxResultsLimit);

			var agent = ctx is ChatToolExecutionContext chatContext
				? _agentManager.TryGetSenderAgentDescriptor(chatContext.Message)
				: null;

			var builder = new StringBuilder();
			foreach (var provider in _providers)
			{
				if (!allKinds && (kindsFilter & provider.Kind) == 0)
					continue;

				var body = provider.Search(query, agent, detailed, maxResults, maxDetailedResults: 10);
				if (string.IsNullOrWhiteSpace(body))
					continue;

				if (builder.Length > 0)
					builder.AppendLine();

				var kindStr = _kindByType.First(k => k.Value == provider.Kind).Key;
				builder.Append("**").Append(provider.Title).Append($" (`{kindStr}`)").Append("** - ")
					.Append(provider.UsageHint).AppendLine(":");
				builder.AppendLine(body);
			}

			ctx.Call.SetStatus(MaterialIconKind.Search, $"**{query}**");
			ctx.Call.UseMarkdown = true;

			if (builder.Length == 0)
			{
				ctx.Call.SetResult($"No addons matched \"{query}\". Try different or fewer terms" +
					(allKinds ? "." : " or omit the 'kinds' filter."));
				return ToolExecutionResult.Succeeded;
			}

			ctx.Call.SetResult(builder.ToString());
			return ToolExecutionResult.Succeeded;
		}

		private ToolExecutionResult ListAvailableAddons(
			IToolExecutionContext ctx,
			[Description("Optional filters by addon type. Omit the parameter to use all available kinds.")]
			string[]? kinds = null,
			[Description("Include short descriptions of every addon listed.")]
			bool descriptions = false)
		{
			var kindsError = TryParseKinds(kinds, out var kindsFilter, out var allKinds);
			if (kindsError is not null)
				return CreateError(ctx.Call, kindsError, MaterialIconKind.FormatListBulleted);

			var agent = ctx is ChatToolExecutionContext chatContext
				? _agentManager.TryGetSenderAgentDescriptor(chatContext.Message)
				: null;

			var builder = new StringBuilder();
			foreach (var provider in _providers)
			{
				if (!allKinds && (kindsFilter & provider.Kind) == 0)
					continue;

				var body = provider.List(agent, descriptions);
				if (string.IsNullOrWhiteSpace(body))
					continue;

				if (builder.Length > 0)
					builder.AppendLine();

				var kindStr = _kindByType.First(k => k.Value == provider.Kind).Key;
				builder.Append("**").Append(provider.Title).Append($" (`{kindStr}`)").Append("** - ")
					.Append(provider.UsageHint).AppendLine(":");
				builder.AppendLine(body);
			}

			ctx.Call.SetStatusIcon(MaterialIconKind.FormatListBulleted);
			ctx.Call.UseMarkdown = true;

			if (builder.Length == 0)
			{
				ctx.Call.SetResult(allKinds
					? "No addons are available to you."
					: "No addons are available for the specified kinds.");
				return ToolExecutionResult.Succeeded;
			}

			ctx.Call.SetResult(builder.ToString());
			return ToolExecutionResult.Succeeded;
		}

		private ToolExecutionResult GetAddonInfo(
			[Description("The exact addon name, it can be a tool name or skill name, optionally prefixed with kind, e.g. 'skills/<skill name>'.")]
			[MainArgument]
			string name,
			IToolExecutionContext ctx)
		{
			if (string.IsNullOrWhiteSpace(name))
				return CreateError(ctx.Call, "The addon name must not be empty.", MaterialIconKind.Information);

			name = name.Trim();
			var agent = ctx is ChatToolExecutionContext chatContext
				? _agentManager.TryGetSenderAgentDescriptor(chatContext.Message)
				: null;

			var builder = new StringBuilder();
			bool hasFatal = false;

			void AppendHeader(IAddonAgenticSearchProvider provider)
			{
				if (builder.Length > 0)
					builder.AppendLine();
				builder.Append("**").Append(provider.Title).Append("** - ")
					.Append(provider.UsageHint).AppendLine(":");
			}

			void TryAppendInfo(IAddonAgenticSearchProvider provider, string addonName)
			{
				switch (provider.Info(addonName, agent))
				{
					case { State: AddonInfoState.NotInSet }:
						return;

					case { State: AddonInfoState.Found, Body: { } body, Diagnostic: var diagnostic }:
						AppendHeader(provider);
						builder.AppendLine(body);
						AddonSearchFormatting.AppendDiagnostic(builder, diagnostic);
						return;

					case { State: AddonInfoState.Fatal, Diagnostic: var diagnostic }:
						hasFatal = true;
						AppendHeader(provider);
						builder.Append("Addon `").Append(addonName)
							.AppendLine("` is present in the addon set but has a fatal diagnostic, so it cannot be used. Normal addon information is not shown.");
						AddonSearchFormatting.AppendDiagnostic(builder, diagnostic);
						return;

					case { State: AddonInfoState.Disabled, Diagnostic: var diagnostic }:
						AppendHeader(provider);
						builder.Append("Addon `").Append(addonName)
							.AppendLine("` exists but is not enabled for this agent (or chat). The user has to enable it in their settings in the UI - **Chat settings → Addons**.");
						AddonSearchFormatting.AppendDiagnostic(builder, diagnostic);
						return;
				}
			}

			foreach (var (kindString, kind) in _kindByType)
			{
				if (name.Length > kindString.Length + 1 &&
					name.StartsWith(kindString + "/", StringComparison.OrdinalIgnoreCase))
				{
					foreach (var provider in _providers)
					{
						if (provider.Kind != kind)
							continue;

						var realName = name[(kindString.Length + 1)..];
						TryAppendInfo(provider, realName);
					}
				}
			}

			foreach (var provider in _providers)
			{
				TryAppendInfo(provider, name);
			}

			ctx.Call.SetStatus(MaterialIconKind.Information, $"**{name}**");
			ctx.Call.UseMarkdown = true;

			if (builder.Length == 0)
			{
				ctx.Call.SetResult($"No addon named \"{name}\" is present in the addon set. " +
					"The addon pack may be disabled, or the addon file is outside the scanned addon folders (or the name is misspelled). " +
					"Use `addon-list_available` to see the exact available names.");
				return ToolExecutionResult.Failed;
			}

			ctx.Call.SetResult(builder.ToString());
			return hasFatal ? ToolExecutionResult.Failed : ToolExecutionResult.Succeeded;
		}

		/// <summary>
		/// Fills the argument schema of the tools with the actual addon type strings accepted by the
		/// 'kinds' parameter: the values are the <see cref="IAddonTypeDescriptor.Type"/> strings of the
		/// descriptors that have a provider, so the model always sees the real list.
		/// </summary>
		private void ModifyArgumentSchema(string name, JsonObject schema)
		{
			if (name != "kinds")
				return;

			var kindsProperty = schema;

			var values = new JsonArray();
			foreach (var type in _kindByType.Keys)
				values.Add(type);

			if (kindsProperty["items"] is JsonObject items)
				items["enum"] = values;
			else
				kindsProperty["items"] = new JsonObject { ["type"] = "string", ["enum"] = values };

			kindsProperty["description"] =
				$"Optional filters by addon type: {string.Join(", ", _kindByType.Keys.Select(type => $"'{type}'"))}. " +
				"Omit the parameter to use all available kinds.";
		}

		/// <summary>
		/// Converts the specified addon type filters into <see cref="AddonKind"/> flags. An omitted or
		/// empty filter selects every available kind.
		/// </summary>
		/// <returns>The error message of the unknown filter values, or <see langword="null"/> when the filters are valid.</returns>
		private string? TryParseKinds(IEnumerable<string>? values, out AddonKind kinds, out bool allKinds)
		{
			if (values is null)
			{
				kinds = AddonKind.None;
				allKinds = true;
				return null;
			}

			var result = AddonKind.None;
			kinds = AddonKind.None;
			allKinds = false;

			foreach (var value in values)
			{
				if (string.IsNullOrWhiteSpace(value))
					continue;

				if (!_kindByType.TryGetValue(NormalizeType(value), out var kind))
					return $"Unknown addon kind '{value}'. Valid kinds: {string.Join(", ", _kindByType.Keys)}.";

				result |= kind;
			}

			if (result != AddonKind.None)
				kinds = result;

			return null;
		}

		private static string NormalizeType(string type)
		{
			return type.Replace('\\', '/').Trim().Trim('/');
		}

		private static ToolExecutionResult CreateError(IToolCall call, string message, VisualIconKind? icon = null)
		{
			call.SetStatusIcon(icon ?? (VisualIconKind)MaterialIconKind.Search);
			call.SetResult(message);
			call.UseMarkdown = true;
			return ToolExecutionResult.Failed;
		}
	}
}
