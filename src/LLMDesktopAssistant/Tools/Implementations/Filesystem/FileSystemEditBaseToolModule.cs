using System.Text;
using System.Text.Json.Nodes;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Support;
using LLMDesktopAssistant.Tools.MVVM.Diff;
using LLMDesktopAssistant.Utils.Files;
using Material.Icons;
using ModelContextProtocol.Protocol;

namespace LLMDesktopAssistant.Tools.Implementations.Filesystem
{
	/// <summary>
	/// The shared machinery of the filesystem edit family: the preview-stage diff card, the approval
	/// provider that turns it interactive and awaits the user, and the result shape the main executor
	/// reports.
	/// </summary>
	/// <remarks>
	/// The family does not decide anything inside <c>Main</c>. Preview computes the full new content and
	/// attaches a read-only diff; the approval provider (running in the confirmation stage) makes the same
	/// card interactive and records the decision in the shared context; <c>Main</c> only writes the content
	/// the context carries. Without an approval payload (policy auto-approve, a restart, or a test that
	/// calls the executor directly) the previewed content is written whole.
	/// </remarks>
	public abstract class FileSystemEditBaseToolModule : ToolModule
	{
		/// <summary>
		/// The shared state of one filesystem edit.
		/// </summary>
		protected abstract class DiffSharedContext
		{
			public string Path { get; init; } = string.Empty;

			public AddonKind AddonKind { get; init; }

			/// <summary>
			/// The file as preview read it, so the write can put the same encoding, byte order mark and
			/// line ending back instead of letting .NET pick UTF-8 without a preamble.
			/// </summary>
			public TextFileContent? Source { get; init; }

			public string OriginalContent { get; init; } = string.Empty;

			public string PreviewedContent { get; init; } = string.Empty;

			public HunkGroups FullDiff { get; init; } = new() { Groups = [] };

			/// <summary>
			/// How the call ends before execution, or <see langword="null"/> to continue: <see langword="true"/>
			/// stops it as a success with a result, <see langword="false"/> stops it as a failure. The
			/// recomputation stage owns this value, so no stage downstream has to test for a missing context.
			/// </summary>
			public bool? Interrupt { get; set; }

			/// <summary>
			/// The read-only diff card attached by preview, or <see langword="null"/> when there is no UI.
			/// </summary>
			public TextDiffAdditionalViewModel? DiffView { get; init; }

			public bool? Approved { get; set; }

			public HunkGroups? AppliedDiff { get; set; }

			public HunkGroups? RejectedDiff { get; set; }

			/// <summary>
			/// The content the main executor writes: the approved subset when the user narrowed it, the
			/// previewed content otherwise.
			/// </summary>
			public string? ApprovedContent { get; set; }

			public string EffectiveContent => ApprovedContent ?? PreviewedContent;
		}

		/// <summary>
		/// The outcome of one edit, as the main executor reports it.
		/// </summary>
		protected sealed class DiffResult
		{
			public required HunkGroups Diff { get; init; }

			public required HunkGroups AppliedDiff { get; init; }

			public required HunkGroups RejectedDiff { get; init; }

			public required string NewContent { get; init; }
		}

		/// <summary>
		/// Computes the diff and, when a user interface exists, attaches a read-only card to the call.
		/// The approval provider later flips the same card to interactive mode.
		/// </summary>
		protected static (TextDiffAdditionalViewModel? View, HunkGroups Diff) PrepareDiff(
			IToolExecutionContext ctx, string path, string originalContent, string newContent)
		{
			var diff = UnifiedDiff.Compute(originalContent, newContent, contextLines: 3);

			if (!ctx.RunningInUi)
				return (null, diff);

			var view = new TextDiffAdditionalViewModel
			{
				IsReadOnly = true
			};
			view.LoadFromHunkGroups(diff);
			ctx.Call.AddAttachment(view);

			return (view, diff);
		}

		/// <summary>
		/// Turns the diff card into the approval surface of the call: an editable card for <c>Ask</c>, a
		/// read-only one for the decisions nobody will ask about, plus the callbacks the confirmation stage
		/// drives.
		/// </summary>
		/// <param name="ctx">The invocation being confirmed.</param>
		/// <param name="shared">The shared state of the edit, or <see langword="null"/>.</param>
		/// <param name="ct">Cancellation of the invocation.</param>
		/// <returns>The approval payload, or <see langword="null"/> when there is nothing to configure.</returns>
		protected static Task<ToolApprovalContext?> InitializeDiffApprovalAsync(
			IToolExecutionContext ctx, DiffSharedContext? shared, CancellationToken ct)
		{
			if (shared is null)
				return Task.FromResult<ToolApprovalContext?>(null);

			var view = shared.DiffView;

			// Only the card that will be answered becomes editable; every other decision leaves it read-only.
			if (view is not null && ctx.PolicyDecision == ToolPolicyDecision.Ask)
				view.IsReadOnly = false;

			return Task.FromResult<ToolApprovalContext?>(new ToolApprovalContext
			{
				RequestedDataSchema = view is null ? null : BuildRejectedHunksSchema(),
				AdditionalContext = view is null ? null : DescribeHunks(view),
				OnDataReceived = (_, data) => ApplyRejectedHunks(view, data),
				OnApproved = context => Approve(shared, context),
				OnRejected = context => Reject(shared, view, context),
				OnCancelled = _ => Cancel(shared, view),
				ValidateDecision = view is null ? null : () => Validate(view)
			});
		}

		/// <summary>
		/// Records an approval: the card is frozen and the enabled hunks become the change that is written.
		/// </summary>
		/// <param name="shared">The shared state of the edit.</param>
		/// <param name="ctx">The invocation being confirmed.</param>
		private static void Approve(DiffSharedContext shared, IToolExecutionContext ctx)
		{
			shared.Approved = true;

			if (shared.DiffView is not { } view)
			{
				shared.AppliedDiff = shared.FullDiff;
				shared.RejectedDiff = EmptyDiff();
				shared.ApprovedContent = shared.PreviewedContent;
				return;
			}

			view.IsReadOnly = true;
			view.IsConfirmed = true;
			shared.AppliedDiff = view.BuildEnabledHunkGroups();
			shared.RejectedDiff = view.BuildDisabledHunkGroups();
			shared.ApprovedContent = view.ApplyToText(shared.OriginalContent);
		}

		/// <summary>
		/// Records a rejection: nothing is applied and the refused hunks travel to the model, so it knows
		/// exactly what the user turned down.
		/// </summary>
		/// <param name="shared">The shared state of the edit.</param>
		/// <param name="view">The diff card, or <see langword="null"/>.</param>
		/// <param name="ctx">The invocation being confirmed.</param>
		private static void Reject(
			DiffSharedContext shared, TextDiffAdditionalViewModel? view, IToolExecutionContext ctx)
		{
			shared.Approved = false;
			shared.AppliedDiff = EmptyDiff();
			shared.RejectedDiff = view?.BuildEnabledHunkGroups() ?? shared.FullDiff;

			if (view is not null)
			{
				view.IsReadOnly = true;
				view.IsConfirmed = false;
			}

			ctx.Call.StatusIcon = MaterialIconKind.FileDiscard;
			ctx.Call.AppendResultLine(shared.RejectedDiff.Value.HasGroups
				? $"""
					[REJECTED CHANGES BY THE USER, THESE ARE NOT APPLIED]:
					{shared.RejectedDiff.Value}
					"""
				: "The user rejected the change, so nothing was applied.");
		}

		/// <summary>
		/// Locks the card when the invocation ends without a decision.
		/// </summary>
		/// <param name="shared">The shared state of the edit.</param>
		/// <param name="view">The diff card, or <see langword="null"/>.</param>
		private static void Cancel(DiffSharedContext shared, TextDiffAdditionalViewModel? view)
		{
			shared.Approved = false;
			shared.AppliedDiff = EmptyDiff();
			shared.RejectedDiff = EmptyDiff();

			if (view is not null)
				view.IsReadOnly = true;
		}

		/// <summary>
		/// The veto the panel consults: an approval with no enabled hunk would write nothing, so say so
		/// instead of silently doing nothing.
		/// </summary>
		/// <param name="view">The diff card.</param>
		/// <returns>The reason the decision cannot be made, or <see langword="null"/>.</returns>
		private static string? Validate(TextDiffAdditionalViewModel view) =>
			view.ChunkViewModels.Any(chunk => chunk.IsEnabled)
				? null
				: "No changes are selected, so there is nothing to apply.";

		/// <summary>
		/// Applies the hunks the advisor asked to drop. Numbers are 1-based and match <see cref="DescribeHunks"/>.
		/// </summary>
		/// <param name="view">The diff card, or <see langword="null"/>.</param>
		/// <param name="data">The data the advisor returned, or <see langword="null"/>.</param>
		private static void ApplyRejectedHunks(TextDiffAdditionalViewModel? view, JsonNode? data)
		{
			if (view is null || data is not JsonObject root || root["rejected_hunks"] is not JsonArray rejected)
				return;

			foreach (var item in rejected)
			{
				if (item is JsonValue value && value.TryGetValue<int>(out var number) &&
					number >= 1 && number <= view.ChunkViewModels.Count)
				{
					view.ChunkViewModels[number - 1].IsEnabled = false;
				}
			}

			view.OnChunkIsEnabledChanged();
		}

		/// <summary>
		/// Describes the hunks as a numbered list, so the advisor can name them in the data it returns.
		/// </summary>
		/// <param name="view">The diff card.</param>
		/// <returns>The numbered list.</returns>
		private static string DescribeHunks(TextDiffAdditionalViewModel view)
		{
			var builder = new StringBuilder();
			builder.Append("Diff hunks, 1-based numbers matching the rejected_hunks array:");

			for (var index = 0; index < view.ChunkViewModels.Count; index++)
			{
				var lines = view.ChunkViewModels[index].Group.Lines;
				builder.AppendLine();
				builder.Append($"  {index + 1}. +{lines.Count(line => line.Kind == '+')} " +
					$"/ -{lines.Count(line => line.Kind == '-')}");
			}

			return builder.ToString();
		}

		/// <summary>
		/// The schema of the only thing the advisor can say about this diff.
		/// </summary>
		/// <returns>The JSON schema.</returns>
		private static JsonObject BuildRejectedHunksSchema() => new()
		{
			["type"] = "object",
			["properties"] = new JsonObject
			{
				["rejected_hunks"] = new JsonObject
				{
					["type"] = "array",
					["description"] = "1-based hunk numbers that should not be applied.",
					["items"] = new JsonObject { ["type"] = "integer", ["minimum"] = 1 }
				}
			}
		};

		/// <summary>
		/// Turns the shared state into the report shape. An invocation without an approval payload (policy
		/// auto-approve, restart, direct executor call) reports the whole previewed change as applied.
		/// </summary>
		protected static DiffResult BuildDiffResult(DiffSharedContext shared)
		{
			if (shared.Approved is null)
			{
				return new DiffResult
				{
					Diff = shared.FullDiff,
					AppliedDiff = shared.FullDiff,
					RejectedDiff = EmptyDiff(),
					NewContent = shared.PreviewedContent
				};
			}

			return new DiffResult
			{
				Diff = shared.FullDiff,
				AppliedDiff = shared.AppliedDiff ?? EmptyDiff(),
				RejectedDiff = shared.RejectedDiff ?? EmptyDiff(),
				NewContent = shared.Approved == true ? shared.EffectiveContent : shared.OriginalContent
			};
		}

		/// <summary>
		/// Builds the report for a direct executor call that never ran preview.
		/// </summary>
		protected static DiffResult BuildUnpreviewedResult(string originalContent, string newContent)
		{
			var diff = UnifiedDiff.Compute(originalContent, newContent, contextLines: 3);

			return new DiffResult
			{
				Diff = diff,
				AppliedDiff = diff,
				RejectedDiff = EmptyDiff(),
				NewContent = newContent
			};
		}

		protected static HunkGroups EmptyDiff() => new() { Groups = [] };
	}
}
