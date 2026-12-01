using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Tools;
using Material.Icons;

namespace LLMDesktopAssistant.LLM.MVVM.Settings;

/// <summary>
/// How much a tool behaviour should worry the reader. A closed set of tiers, so a view maps a tier to a theme
/// role instead of a view model handing out a captured brush.
/// </summary>
public enum ToolBehaviourSeverity
{
	/// <summary>
	/// Harmless.
	/// </summary>
	Safe,

	/// <summary>
	/// Reads or otherwise observes.
	/// </summary>
	Info,

	/// <summary>
	/// Changes something.
	/// </summary>
	Warning,

	/// <summary>
	/// Removes or runs something the user may regret.
	/// </summary>
	Error,

	/// <summary>
	/// Destructive or secret-reading.
	/// </summary>
	Danger,

	/// <summary>
	/// Reaches a system outside the application.
	/// </summary>
	External
}

/// <summary>
/// Represents a single ToolBehaviour flag for display in the UI.
/// Contains icon, severity, and localized tooltip.
/// </summary>
public class ToolBehaviourFlagInfo(ToolBehaviour flag,
	LocaleKeyBase displayName, LocaleKeyBase description,
	VisualIconKind icon, ToolBehaviourSeverity severity)
{
	/// <summary>
	/// The ToolBehaviour flag.
	/// </summary>
	public ToolBehaviour Flag { get; } = flag;

	/// <summary>
	/// Localized display name for the tooltip.
	/// </summary>
	public LocaleKeyBase DisplayName { get; } = displayName;

	/// <summary>
	/// Localized description text for the tooltip.
	/// </summary>
	public LocaleKeyBase Description { get; } = description;

	/// <summary>
	/// Icon to display for this flag.
	/// </summary>
	public VisualIconKind Icon { get; } = icon;

	/// <summary>
	/// How much this flag should worry the reader.
	/// </summary>
	public ToolBehaviourSeverity Severity { get; } = severity;

	/// <summary>
	/// Creates a <see cref="ToolBehaviourFlagInfo"/> for a given ToolBehaviour flag.
	/// </summary>
	public static ToolBehaviourFlagInfo Create(ToolBehaviour flag)
	{
		var key = $"tool.behaviour.{flag.ToString().ToLower()}";
		var displayName = Locale.GetKey(key);
		var description = Locale.GetKey($"{key}.hint");

		return new ToolBehaviourFlagInfo(flag, displayName, description, GetIcon(flag), GetSeverity(flag));
	}

	/// <summary>
	/// Creates one entry per flag the mask carries, or the single neutral entry of an empty mask.
	/// </summary>
	/// <param name="flags">The behaviours to describe.</param>
	public static ImmutableList<ToolBehaviourFlagInfo> CreateForFlags(ToolBehaviour flags)
	{
		var result = ImmutableList.CreateBuilder<ToolBehaviourFlagInfo>();
		foreach (var flag in ToolBehaviours.AllValues)
		{
			if (flags.HasFlag(flag))
			{
				result.Add(Create(flag));
			}
		}
		if (result.Count == 0 && flags is ToolBehaviour.None)
		{
			result.Add(Create(ToolBehaviour.None));
		}
		return result.ToImmutableList();
	}

	/// <summary>
	/// Determines the icon for a behaviour flag.
	/// </summary>
	private static VisualIconKind GetIcon(ToolBehaviour flag) => flag switch
	{
		ToolBehaviour.None => MaterialIconKind.ShieldCheck,
		ToolBehaviour.FileDirectoryCreate => MaterialIconKind.FolderPlus,
		ToolBehaviour.FileRead => MaterialIconKind.FileDocument,
		ToolBehaviour.FileEdit => MaterialIconKind.FileEdit,
		ToolBehaviour.FileDelete => MaterialIconKind.FileRemove,
		ToolBehaviour.DirectoryRead => MaterialIconKind.FolderOpen,
		ToolBehaviour.DirectoryEdit => MaterialIconKind.FolderEdit,
		ToolBehaviour.DirectoryDelete => MaterialIconKind.FolderRemove,
		ToolBehaviour.SemanticMemoryRead => MaterialIconKind.DatabaseEye,
		ToolBehaviour.SemanticMemoryWrite => MaterialIconKind.DatabaseAdd,
		ToolBehaviour.SemanticMemoryDelete => MaterialIconKind.DatabaseRemove,
		ToolBehaviour.SemanticMemoryClear => MaterialIconKind.DatabaseRemove,
		ToolBehaviour.DatabaseRead => MaterialIconKind.DatabaseEye,
		ToolBehaviour.DatabaseChange => MaterialIconKind.DatabaseEdit,
		ToolBehaviour.DatabaseCustomConnect => MaterialIconKind.DatabaseCog,
		ToolBehaviour.ReadSecrets => MaterialIconKind.Key,
		ToolBehaviour.AccessOutsideWorkdir => MaterialIconKind.ExitRun,
		ToolBehaviour.WorkdirChange => MaterialIconKind.FolderArrowRight,
		ToolBehaviour.ClipboardWrite => MaterialIconKind.ClipboardPlus,
		ToolBehaviour.ClipboardRead => MaterialIconKind.ClipboardText,
		ToolBehaviour.InternetAccess => MaterialIconKind.Web,
		ToolBehaviour.LongRunningTask => MaterialIconKind.TimerSand,
		ToolBehaviour.ExecuteExternalProcess => MaterialIconKind.Console,
		ToolBehaviour.PossiblyUnexpected => MaterialIconKind.AlertCircle,
		ToolBehaviour.RunTerminal => MaterialIconKind.Terminal,
		ToolBehaviour.UserInteraction => MaterialIconKind.Account,
		ToolBehaviour.AgentExecution => MaterialIconKind.Robot,
		ToolBehaviour.AddonPackEdit => MaterialIconKind.Package,
		ToolBehaviour.PromptEdit => MaterialIconKind.Cards,
		ToolBehaviour.ScriptEdit => MaterialIconKind.Script,
		ToolBehaviour.MCP => MaterialIconKind.Server,
		ToolBehaviour.Scriptable => MaterialIconKind.AutoFix,
		ToolBehaviour.AdHoc => MaterialIconKind.LightbulbOn,

		_ => MaterialIconKind.HelpCircle
	};

	/// <summary>
	/// Determines how much a behaviour flag should worry the reader.
	/// </summary>
	private static ToolBehaviourSeverity GetSeverity(ToolBehaviour flag) => flag switch
	{
		// Destructive or secret-reading.
		ToolBehaviour.DirectoryDelete => ToolBehaviourSeverity.Danger,
		ToolBehaviour.ReadSecrets => ToolBehaviourSeverity.Danger,
		ToolBehaviour.ExecuteExternalProcess => ToolBehaviourSeverity.Danger,
		ToolBehaviour.SemanticMemoryClear => ToolBehaviourSeverity.Danger,
		ToolBehaviour.AddonPackEdit => ToolBehaviourSeverity.Danger,
		ToolBehaviour.ScriptEdit => ToolBehaviourSeverity.Danger,
		ToolBehaviour.PromptEdit => ToolBehaviourSeverity.Danger,

		// Removing or running something the user may regret.
		ToolBehaviour.FileDelete => ToolBehaviourSeverity.Error,
		ToolBehaviour.PossiblyUnexpected => ToolBehaviourSeverity.Error,
		ToolBehaviour.DatabaseCustomConnect => ToolBehaviourSeverity.Error,
		ToolBehaviour.SemanticMemoryDelete => ToolBehaviourSeverity.Error,
		ToolBehaviour.AgentExecution => ToolBehaviourSeverity.Error,

		// Changing something.
		ToolBehaviour.FileEdit => ToolBehaviourSeverity.Warning,
		ToolBehaviour.DirectoryEdit => ToolBehaviourSeverity.Warning,
		ToolBehaviour.DatabaseChange => ToolBehaviourSeverity.Warning,
		ToolBehaviour.InternetAccess => ToolBehaviourSeverity.Warning,
		ToolBehaviour.RunTerminal => ToolBehaviourSeverity.Warning,
		ToolBehaviour.WorkdirChange => ToolBehaviourSeverity.Warning,
		ToolBehaviour.AccessOutsideWorkdir => ToolBehaviourSeverity.Warning,

		// Observing.
		ToolBehaviour.FileRead => ToolBehaviourSeverity.Info,
		ToolBehaviour.DirectoryRead => ToolBehaviourSeverity.Info,
		ToolBehaviour.FileDirectoryCreate => ToolBehaviourSeverity.Warning,
		ToolBehaviour.DatabaseRead => ToolBehaviourSeverity.Info,
		ToolBehaviour.SemanticMemoryRead => ToolBehaviourSeverity.Info,
		ToolBehaviour.SemanticMemoryWrite => ToolBehaviourSeverity.Info,
		ToolBehaviour.ClipboardRead => ToolBehaviourSeverity.Info,
		ToolBehaviour.ClipboardWrite => ToolBehaviourSeverity.Info,
		ToolBehaviour.LongRunningTask => ToolBehaviourSeverity.Info,
		ToolBehaviour.UserInteraction => ToolBehaviourSeverity.Info,

		// Reaching outside the application.
		ToolBehaviour.MCP => ToolBehaviourSeverity.External,
		ToolBehaviour.Scriptable => ToolBehaviourSeverity.External,
		ToolBehaviour.AdHoc => ToolBehaviourSeverity.External,

		// Harmless.
		ToolBehaviour.None => ToolBehaviourSeverity.Safe,

		_ => ToolBehaviourSeverity.Warning
	};

}
