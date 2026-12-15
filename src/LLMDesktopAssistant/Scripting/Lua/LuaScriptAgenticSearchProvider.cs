using System.Text;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.Search;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.LLM.Services;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The addon tools provider for Lua scripts: renders the script name, description, the load state of the
	/// script in this chat and, in the detailed mode, the namespace, the manuals and the common addon metadata.
	/// </summary>
	/// <remarks>
	/// The effective script set is chat-level (see <see cref="LuaScriptsetCollector.GetAddonsForChat"/>),
	/// and the native API hosts are excluded because they are not user addons. The status line is what tells the
	/// agent that a script it can see in the catalogue is not actually loaded, instead of leaving it to infer that
	/// from a failing namespace lookup.
	/// </remarks>
	[ChatService(typeof(IAddonAgenticSearchProvider))]
	public class LuaScriptAgenticSearchProvider(
		IAddonSetCollector<LuaScriptInfo> collector,
		IAddonSearchService<LuaScriptInfo> searchService,
		LuaService lua)
		: AddonAgenticSearchProvider<LuaScriptInfo>(collector, searchService)
	{
		/// <inheritdoc/>
		public override AddonKind Kind => AddonKind.LuaScript;

		/// <inheritdoc/>
		public override string Title => "Lua scripts";

		/// <inheritdoc/>
		public override string UsageHint => "available in Lua code via their namespace";

		/// <inheritdoc/>
		protected override IEnumerable<LuaScriptInfo> GetCandidates(ChatAgentDescriptor? agent)
		{
			return Collector.GetAddonsForChat();
		}

		/// <inheritdoc/>
		protected override void AppendAddon(StringBuilder builder, LuaScriptInfo script, AddonSearchDetailLevel level)
		{
			AddonSearchFormatting.AppendItem(builder, level, script.Name, script.Description);
			builder.Append("  - status: ")
				.AppendLine(DescribeStatus(lua.Scripts.GetStatus(script.Key, script.IsNative)));

			if (level is AddonSearchDetailLevel.Default)
				return;

			if (!string.IsNullOrEmpty(script.Namespace))
				builder.Append("  - namespace: ").AppendLine(script.Namespace);

			var manuals = AddonSearchFormatting.Inline(script.Manuals, level: level);
			if (!string.IsNullOrEmpty(script.Manuals))
				builder.Append("  - manuals: ").AppendLine(manuals);

			AddonSearchFormatting.AppendMetadata(builder, script.Tags, script.SourcePack?.Name, script.HomeDirectory);
		}

		/// <summary>
		/// Renders the load state of the script as one line the model can act on.
		/// </summary>
		private static string DescribeStatus(LuaScriptLoadStatus status) => status.State switch
		{
			LuaScriptLoadState.Loaded => "loaded",
			LuaScriptLoadState.Unknown => "not loaded yet",
			LuaScriptLoadState.Failed => DescribeFailure(status),
			LuaScriptLoadState.Blocked => DescribeBlocked(status),
			_ => "unknown"
		};

		private static string DescribeFailure(LuaScriptLoadStatus status)
		{
			var message = AddonSearchFormatting.Inline(status.ExceptionMessage);
			return message.Length == 0
				? "not loaded: the body threw while loading"
				: $"not loaded: {message}";
		}

		private static string DescribeBlocked(LuaScriptLoadStatus status)
		{
			var reason = status.BlockedReason switch
			{
				LuaScriptBlockedReason.Invalid => "failed to parse",
				LuaScriptBlockedReason.Disabled => "is disabled in this chat",
				LuaScriptBlockedReason.VersionMismatch => "has an incompatible version",
				_ => "does not exist"
			};

			var text = $"not loaded: dependency '{status.DependencyEntry}' {reason}";
			if (status.DependencyChain.Count > 0)
				text += $" (through {string.Join(", ", status.DependencyChain.Select(key => $"'{key}'"))})";

			return text;
		}
	}
}
