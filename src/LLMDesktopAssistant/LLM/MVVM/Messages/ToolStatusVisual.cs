using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Tools.Execution.Domain;
using Material.Icons;

namespace LLMDesktopAssistant.LLM.MVVM.Messages
{
	/// <summary>
	/// Which glyph the state badge draws.
	/// </summary>
	/// <remarks>
	/// Its own vocabulary, deliberately not the icon set of the tools: the hero glyph carries the tool's
	/// identity, so a badge glyph may never repeat it.
	/// </remarks>
	public enum ToolBadgeKind
	{
		/// <summary>
		/// Arguments are still being generated.
		/// </summary>
		Dot,

		/// <summary>
		/// Waiting in the synchronization queue, or about to run.
		/// </summary>
		Hourglass,

		/// <summary>
		/// Waiting for the user's decision.
		/// </summary>
		Question,

		/// <summary>
		/// Finished successfully.
		/// </summary>
		Check,

		/// <summary>
		/// Failed.
		/// </summary>
		Alert,

		/// <summary>
		/// Refused by the user.
		/// </summary>
		Close,

		/// <summary>
		/// Cancelled, or refused by something other than the user.
		/// </summary>
		Cancel,

		/// <summary>
		/// Cut off when the application closed.
		/// </summary>
		Interrupted
	}

	/// <summary>
	/// The tint of a text the card reads: the hero glyph and the summary line.
	/// </summary>
	public enum ToolTextTone
	{
		/// <summary>
		/// The foreground of an active call.
		/// </summary>
		Primary,

		/// <summary>
		/// Supporting text.
		/// </summary>
		Secondary,

		/// <summary>
		/// A finished call whose state no longer matters.
		/// </summary>
		Tertiary,

		/// <summary>
		/// A failure the reader has to notice.
		/// </summary>
		Error
	}

	/// <summary>
	/// The wash of the chip that words why the user is being asked.
	/// </summary>
	public enum ToolStateChipTone
	{
		/// <summary>
		/// The tool asks for a decision.
		/// </summary>
		Warning,

		/// <summary>
		/// The user refused the call.
		/// </summary>
		Danger,

		/// <summary>
		/// A rule, a hook or the advisor refused it.
		/// </summary>
		Neutral
	}

	/// <summary>
	/// The look of one tool call state: the badge glyph, the tones the view maps to theme roles, and the chip
	/// that names the cause.
	/// </summary>
	/// <remarks>
	/// A closed immutable set, so <see cref="For"/> hands out shared instances. The tones are opaque states for
	/// the view, never brushes: a brush held here would freeze the theme variant it was created under.
	/// </remarks>
	public sealed class ToolStatusVisual
	{
		private static readonly ToolStatusVisual none =
			new(ToolBadgeKind.Dot, ToolTextTone.Secondary, ToolTextTone.Secondary);

		private static readonly ToolStatusVisual queued =
			new(ToolBadgeKind.Hourglass, ToolTextTone.Tertiary, ToolTextTone.Secondary);

		private static readonly ToolStatusVisual busy =
			new(ToolBadgeKind.Hourglass, ToolTextTone.Primary, ToolTextTone.Secondary, isBusy: true);

		private static readonly ToolStatusVisual waiting =
			new(ToolBadgeKind.Question, ToolTextTone.Primary, ToolTextTone.Secondary,
				ToolStateChipTone.Warning, "tool.call.chip.needs_approval");

		private static readonly ToolStatusVisual success =
			new(ToolBadgeKind.Check, ToolTextTone.Tertiary, ToolTextTone.Secondary);

		private static readonly ToolStatusVisual error =
			new(ToolBadgeKind.Alert, ToolTextTone.Tertiary, ToolTextTone.Error);

		private static readonly ToolStatusVisual rejectedByUser =
			new(ToolBadgeKind.Close, ToolTextTone.Tertiary, ToolTextTone.Secondary,
				ToolStateChipTone.Danger, "tool.call.chip.rejected_by_user");

		private static readonly ToolStatusVisual rejectedByHook =
			new(ToolBadgeKind.Cancel, ToolTextTone.Tertiary, ToolTextTone.Secondary,
				ToolStateChipTone.Neutral, "tool.call.chip.rejected_by_hook");

		private static readonly ToolStatusVisual rejectedByAdvisor =
			new(ToolBadgeKind.Cancel, ToolTextTone.Tertiary, ToolTextTone.Secondary,
				ToolStateChipTone.Neutral, "tool.call.chip.rejected_by_advisor");

		private static readonly ToolStatusVisual rejectedByPolicy =
			new(ToolBadgeKind.Cancel, ToolTextTone.Tertiary, ToolTextTone.Secondary,
				ToolStateChipTone.Neutral, "tool.call.chip.denied_by_policy");

		private static readonly ToolStatusVisual rejected =
			new(ToolBadgeKind.Cancel, ToolTextTone.Tertiary, ToolTextTone.Secondary);

		private static readonly ToolStatusVisual cancelled =
			new(ToolBadgeKind.Cancel, ToolTextTone.Tertiary, ToolTextTone.Tertiary);

		private static readonly ToolStatusVisual interrupted =
			new(ToolBadgeKind.Interrupted, ToolTextTone.Tertiary, ToolTextTone.Tertiary);

		private ToolStatusVisual(ToolBadgeKind badge, ToolTextTone hero, ToolTextTone summary,
			ToolStateChipTone? chip = null, string? chipTextKey = null, bool isBusy = false)
		{
			Badge = badge;
			Hero = hero;
			Summary = summary;
			Chip = chip;
			ChipText = chipTextKey is null ? null : Locale.GetKey(chipTextKey);
			IsBusy = isBusy;
		}

		/// <summary>
		/// The glyph the state badge draws.
		/// </summary>
		public ToolBadgeKind Badge { get; }

		/// <summary>
		/// Whether the badge draws a progress ring instead of its glyph.
		/// </summary>
		public bool IsBusy { get; }

		/// <summary>
		/// The tint of the tool's own glyph.
		/// </summary>
		public ToolTextTone Hero { get; }

		/// <summary>
		/// The tint of the summary line.
		/// </summary>
		public ToolTextTone Summary { get; }

		/// <summary>
		/// The wash of the state chip, or <see langword="null"/> when no chip is shown.
		/// </summary>
		public ToolStateChipTone? Chip { get; }

		/// <summary>
		/// The words of the state chip, or <see langword="null"/> when no chip is shown.
		/// </summary>
		public LocaleKeyBase? ChipText { get; }

		/// <summary>
		/// Whether the card shows a state chip.
		/// </summary>
		public bool HasChip => ChipText is not null;

		/// <summary>
		/// Resolves the look of a status. A refusal is the only state whose look depends on who decided.
		/// </summary>
		/// <param name="status">The status of the call.</param>
		/// <param name="source">The layer that decided, when the call carries a reason.</param>
		/// <returns>The shared look of that state.</returns>
		public static ToolStatusVisual For(ToolStatus status, ToolDecisionSource? source) => status switch
		{
			ToolStatus.None or ToolStatus.Pending => none,
			ToolStatus.Queued => queued,
			ToolStatus.PreExecuting or ToolStatus.Executing => busy,
			ToolStatus.WaitingForApproval => waiting,
			ToolStatus.Success => success,
			ToolStatus.Error => error,
			ToolStatus.Rejected => ForRejection(source),
			ToolStatus.Cancelled => cancelled,
			ToolStatus.ExecutionInterrupted => interrupted,
			_ => none
		};

		private static ToolStatusVisual ForRejection(ToolDecisionSource? source) => source switch
		{
			ToolDecisionSource.User => rejectedByUser,
			ToolDecisionSource.Hook => rejectedByHook,
			ToolDecisionSource.Advisor => rejectedByAdvisor,
			ToolDecisionSource.ApprovalLevel or ToolDecisionSource.PolicyMask
				or ToolDecisionSource.Specifier or ToolDecisionSource.Memorization => rejectedByPolicy,
			_ => rejected
		};
	}
}
