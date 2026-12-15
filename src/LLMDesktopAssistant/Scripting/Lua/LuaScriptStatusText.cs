using LLMDesktopAssistant.Addons.MVVM;
using LLMDesktopAssistant.Addons.Search;
using LLMDesktopAssistant.Localization;
using Material.Icons;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The presentation decisions of a load status: icon, theme role, label and the wording of the failure body.
	/// </summary>
	/// <remarks>
	/// The chip, the block and the group chip all go through this class, so the three can never tell different
	/// stories about the same state.
	/// </remarks>
	internal static class LuaScriptStatusText
	{
		private const int StackLines = 3;

		/// <summary>
		/// Gets the icon of the chip of the status.
		/// </summary>
		public static VisualIconKind Icon(LuaScriptLoadStatus status) => status.State switch
		{
			LuaScriptLoadState.Loaded => MaterialIconKind.CheckCircle,
			LuaScriptLoadState.Failed => MaterialIconKind.AlertCircle,
			LuaScriptLoadState.Blocked => MaterialIconKind.LinkVariantOff,
			_ => MaterialIconKind.HelpCircle
		};

		/// <summary>
		/// Gets the severity the chip is painted with. The card view turns it into the Status roles of the theme.
		/// </summary>
		public static AddonCardChipSeverity Severity(LuaScriptLoadStatus status) => status.State switch
		{
			LuaScriptLoadState.Loaded => AddonCardChipSeverity.Success,
			LuaScriptLoadState.Failed => AddonCardChipSeverity.Error,
			LuaScriptLoadState.Blocked => AddonCardChipSeverity.Warning,
			_ => AddonCardChipSeverity.None
		};

		/// <summary>
		/// Determines whether the state is shown on the card at all.
		/// </summary>
		/// <remarks>
		/// A native host never reports "loaded": it is not loaded from a file, so the chip would only add noise.
		/// A native host that throws is still a failure the user has to see, because nothing else surfaces it.
		/// </remarks>
		public static bool IsShown(LuaScriptLoadStatus status) => status.State switch
		{
			LuaScriptLoadState.Failed => true,
			LuaScriptLoadState.Loaded or LuaScriptLoadState.Blocked => !status.IsNative,
			_ => false
		};

		/// <summary>
		/// Gets the label of the chip of the status.
		/// </summary>
		public static LocaleKeyBase Label(LuaScriptLoadStatus status) => status.State switch
		{
			LuaScriptLoadState.Loaded => Locale.GetKey("card.scripts.status.loaded"),
			LuaScriptLoadState.Failed => Locale.GetKey("card.scripts.status.failed"),
			LuaScriptLoadState.Blocked => Locale.GetKey("card.scripts.status.blocked"),
			_ => Locale.GetKey("card.scripts.status.unknown")
		};

		/// <summary>
		/// Gets the tooltip of the chip of the status.
		/// </summary>
		public static LocaleKeyBase? ToolTip(LuaScriptLoadStatus status) => status.State switch
		{
			LuaScriptLoadState.Loaded => Locale.GetKey("card.scripts.status.loaded.hint"),
			LuaScriptLoadState.Failed => Locale.GetConstKey(Inline(status.ExceptionMessage)),
			LuaScriptLoadState.Blocked => Locale.GetFormattedKey("card.scripts.status.blocked.hint",
				status.DependencyEntry, Reason(status)),
			_ => null
		};

		/// <summary>
		/// Builds the body of the block that explains the status.
		/// </summary>
		public static string Body(LuaScriptLoadStatus status)
		{
			var lines = new List<string>();

			if (status.State == LuaScriptLoadState.Failed)
				AppendFailure(lines, status);
			else if (status.State == LuaScriptLoadState.Blocked)
				AppendBlocked(lines, status);

			if (status.LastAttempt is { } attempt)
				lines.Add(Locale.Format("card.scripts.status.block.attempt", attempt.ToLocalTime().ToString("g")));

			return string.Join('\n', lines);
		}

		private static void AppendFailure(List<string> lines, LuaScriptLoadStatus status)
		{
			var message = string.IsNullOrWhiteSpace(status.ExceptionMessage)
				? Locale.Get("card.scripts.status.block.failed.unknown")
				: status.ExceptionMessage.Trim();

			lines.Add(Locale.Format("card.scripts.status.block.failed", message));

			if (!string.IsNullOrEmpty(status.ExceptionType))
				lines.Add(Locale.Format("card.scripts.status.block.type", status.ExceptionType));

			if (string.IsNullOrEmpty(status.StackTrace))
				return;

			var frames = status.StackTrace.Split('\n',
				StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

			lines.AddRange(frames.Take(StackLines));
			if (frames.Length > StackLines)
				lines.Add("...");
		}

		private static void AppendBlocked(List<string> lines, LuaScriptLoadStatus status)
		{
			lines.Add(Locale.Format("card.scripts.status.block.blocked", status.DependencyEntry, Reason(status)));

			if (status.DependencyChain.Count > 0)
				lines.Add(Locale.Format("card.scripts.status.block.chain",
					string.Join(" -> ", status.DependencyChain)));
		}

		private static string Reason(LuaScriptLoadStatus status) => status.BlockedReason switch
		{
			LuaScriptBlockedReason.Invalid => Locale.Get("card.scripts.status.reason.invalid"),
			LuaScriptBlockedReason.Disabled => Locale.Get("card.scripts.status.reason.disabled"),
			LuaScriptBlockedReason.VersionMismatch => Locale.Get("card.scripts.status.reason.version-mismatch"),
			_ => Locale.Get("card.scripts.status.reason.missing")
		};

		private static string Inline(string? text)
		{
			var inline = AddonSearchFormatting.Inline(text);
			return inline.Length > 0 ? inline : Locale.Get("card.scripts.status.failed.hint");
		}
	}
}
