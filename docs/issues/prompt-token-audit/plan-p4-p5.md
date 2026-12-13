# Prompt token audit - phases 4 and 5: preview and message extensions

> Continues `spec.md` (the design authority) and `plan-p2-p3.md` (the footprint core and the cards).
> Written after the grilling session of 2026-12-13 20:12-20:37, which settled the payload of the preview,
> the truth per mode and where the async boundary goes.
>
> Status: phase 4 in progress in this effort; phase 5 follows it in the same session if nothing blows up.

## 1. Decisions settled in the session

| # | Decision |
|---|---|
| 1 | The preview text is `header.Text` alone. The summary checkpoint block is a **separate** message, so it gets a row in the table and its estimate is added to the total; it is never folded into the text |
| 2 | Deltas, live-tail reminders and stamps are per-message text: one line says so and points at the messages |
| 3 | `Static` shows `agent.Context.Snapshot` with a **single-row** table, because a frozen snapshot keeps no section states; with no snapshot yet the block says it will be created on the first request |
| 4 | `Hybrid` shows the stored `anchor.Snapshot.Text` as the text and re-renders `anchor.Sections` for the table; the two are never compared, because a re-render disagreeing with a historical text is the normal state of an old anchor, not a defect |
| 5 | `Hybrid` without an effective anchor shows the live render plus "the anchor will be recreated on the next message" |
| 6 | The anchor is located by a **read-only** `PromptAnchorLocator`; the processor uses the same query and keeps its writes |
| 7 | The async boundary is capture, not render: `RenderState` stays a pure function of the stored state, `CaptureStateAsync` is guarded per section in the preview, and a section that does not answer becomes a warning row. The composer is not guarded yet - that arrives with scriptable anchored sections, where a vanishing section needs its own notification |
| 8 | Section accounting is the section's own: `IPromptSectionAccountant.Account(state)`, backed by an optional per-kind `IPromptSectionFootprintProvider<TState>`. Non-addon sections report their total only |
| 9 | Tools are not outsiders: the system prompt is the text plus the tools, so the `Tools` section counts the definitions as its items and reports them in its own total. There is no "outside the text" quantity |
| 10 | The block has **one** total - the sum of its rows. Nothing is counted twice and nothing sits outside the whole |
| 10a | Section names come from the prompt-context addon (`NameKey`); no table of discriminators, because a scriptable section would have no entry in it |
| 10b | The block shows a pie of the sections; the chart is a reusable `Controls/Charts/PieChart` with a generated palette, not a one-off drawing |
| 11 | Recompute is debounced (~400 ms) on any change of the settings the page edits and runs off the UI thread; a newer request cancels the older one. On the context page the block sits at the very top and starts collapsed; on the prompt page it replaces the bare preview and starts open |
| 12 | Phase 5: `anchor` and `debug` target both message kinds, `deltas`/`stamps`/`notifications` target assistant messages only, one `Order` block 60-64 |
| 13 | Phase 5: the debug dialog lists the additional-data types a message carries and says the full viewer is not written yet |
| 14 | Phase 5: `PromptAuditService` is the one accounting engine; the anchor dialog shows the table plus the snapshot text collapsed |
| 15 | A toolbar button follows its message's additional data: it subscribes to the collection instead of snapshotting `IsVisible` at construction, because the anchor, deltas and stamps are written after the message view exists |
| 16 | No drift warning on an anchor: a re-render disagreeing with a historical text is the normal state of an old anchor, and comparing per-fragment estimates can never agree |
| 17 | The context page: the preview sits at the top, the mode is a `TabStrip` with icons, the static snapshot block is visible only in `Static`, the max-visible-rounds block only outside `Hybrid` |

## 2. Amendments to the spec

Applied to `spec.md` in the same session:

- **§4** - the summary checkpoint block is a separate user message, not part of the `SystemMessage`.
- **§9.2** - the payload of the block (summary row, tools row, one total, the rounding note), the truth
  table per mode extended with the snapshot-missing row, and the two obligations: the scan
  is read-only, the render stays sync while the capture is guarded.
- **§9.3** - stamps have no message-level snapshot; the debug stub lists the data types.
- **§10** - the seams table follows §6 (item and name totals come from the section's own fragments), and
  names the locator, the merge rule and the audit service.
- **§11, §12** - phase 4 restated; the tests of the preview added.
- **§13** - the scriptable-context risk replaced by the scriptable-anchored-section risk and the
  invariant that keeps it harmless; the `Static` breakdown gap recorded as deliberate.

## 3. Phase 4 - what gets built

| Piece | Where |
|---|---|
| `PromptSectionFootprint` (renamed from `AddonFootprintSection`, gains `External` and `OfText`) | `Prompting/Footprints/` |
| `IPromptSectionAccountant` - what a section can answer about its own state | `Prompting/Context/` |
| `IPromptSectionFootprintProvider<TState>` - the optional per-kind implementation | `Prompting/Context/` |
| `SkillsFootprintProvider`, `SubAgentsFootprintProvider`, `ToolsFootprintProvider` | `Prompting/Context/Providers/<Kind>/` |
| `PromptAnchorLocator` + `PromptAnchorLocation` - the pure scan | `LLM/Services/Prompting/` |
| `PromptSummaryBlock` - the one owner of the `<summary>` wrapper | `Prompting/Context/` |
| `PromptSectionExtensions.MergeHeader` - the one owner of the merge rule | `Prompting/Context/` |
| `PromptAuditService`, `PromptAuditReport`, `PromptAuditRow` | `LLM/Services/Prompting/` |
| `PromptPreviewViewModel`, `PromptAuditRowViewModel`, `PromptPreviewView` | `LLM/MVVM/Settings/Agents/` |

The locator also fixes a trap found while extracting it: the processor's scan walks the whole window and
keeps overwriting, so it ends on the **oldest** anchor after the boundary while its comment promises the
newest. Only a chat whose boundary moved backwards can tell the two apart, and there the newest anchor is
the one that encodes newer state.

## 4. Phase 5 - what gets built

Five `MessageExtension` classes under `UIExtensions/MessageExtensions/` and their dialogs:

| Extension | Icon | Targets | Visible when |
|---|---|---|---|
| anchor footprints | `Anchor` | both | the message carries `PromptStateAnchorMessageData` |
| deltas | `Delta` | assistant | the message carries `PromptStateDeltaMessageData` |
| stamps | `BookmarkOutline` | assistant | `PromptSupersedeStampMessageData` |
| notifications | `BellOutline` | assistant | `PromptNotificationMessageData` |
| all additional data (debug) | `BugOutline` | both | always |

The anchor dialog asks `PromptAuditService.BuildForAnchor` for the report built from the stored anchor, so the
table is the one the preview already shows. Without the agent there is nothing to re-render, so the rows are
empty and the frozen text is all the dialog has.

## 4.1 Layout of phase 5

| Piece | Where |
|---|---|
| `PromptAuditReportViewModel`, `PromptAuditReportView` | `LLM/MVVM/PromptAudit/` - the one projection of a report, used by the preview and by the anchor dialog |
| `PromptAuditRowViewModel` | same folder - a row belongs to the table, not to the settings page |
| `PromptAnchorFootprintDialogViewModel` + view | same folder |
| `PromptTextBlocksDialogViewModel`, `PromptTextBlockViewModel` + view | same folder - deltas, stamps and notifications share it |
| `AdditionalDataDialogViewModel` + view | `LLM/MVVM/Additional/` - the dialog is about additional data, not about prompt tokens |
| anchor / delta / stamp / notification extensions | `UIExtensions/MessageExtensions/PromptAudit/` |
| the debug extension | `UIExtensions/MessageExtensions/` - flat, like the other single extensions |

The preview shrinks to the toggle, the debounce and the recompute triggers; the report itself is the shared
control. `Additional` is the folder of `AdditionalChatData` and its surfaces, so nothing of the audit may live
there.

## 5. Verification

- `dotnet build src/LLMDesktopAssistant/LLMDesktopAssistant.csproj`
- `dotnet build src/LLMDesktopAssistant.Desktop/...csproj -p:UseArtifactsOutput=true -p:ArtifactsPath=<temp>`
- `dotnet test tests/LLMDesktopAssistant.Tests`
- Manual: both themes, the narrow side panel, a `Dynamic` chat, a `Hybrid` chat with a fresh anchor and
  one whose templates changed (hard to stage by hand: touch a section template and restart), a chat
  whose newest checkpoint is newer than its anchor.

## 5.1 Deviations and traps met while implementing

- **The debug dialog is not part of the audit.** It lists the additional data a message carries, so it lives in the
  `Additional` domain and its extension sits with the other single extensions instead of in the audit group.
- **One report view model, two hosts.** The first cut duplicated the projection in the preview and planned a second
  copy for the anchor dialog; the shared `PromptAuditReportViewModel` + `PromptAuditReportView` removed it.
- **`IsVisible` on an element that also sets `DataContext` binds against the new context.** The preview's report view
  is wrapped in a `Panel` that owns the visibility, otherwise Avalonia looks for `IsExpanded` on the report.
- **The drift warning was removed.** It compared the sum of the re-rendered rows with the estimate of the frozen
  text, and per-fragment estimates never add up to the whole (the phase-2 lesson), so it fired on every anchor. A byte
  comparison would be exact but would fire after any addon edit, because an anchor is historical. The status line now
  says that the rows are rendered by current code, and nothing else is claimed.
- **A toolbar button cannot snapshot its own visibility.** Message extensions are created with the message, and the
  anchor, the deltas and the stamps are written into `AdditionalData` later; each button therefore subscribes to the
  collection and recomputes `IsVisible`.

## 5.2 Found on the way, outside the audit

- **`ChatDatabase(null)` was not a private database.** It opened LiteDB as `Filename=:memory:`, and LiteDB caches
  memory databases by connection string for the whole process, so two scratch databases were one database. In the test
  suite that surfaced as `SwitchBranch_SwitchesBetweenBranches_AndReloadsMessages` failing with a duplicate `_id`
  whenever another class opened a scratch database in parallel; in the application it would mean two `OpenMemoryChat`
  calls sharing one store. The instance now owns a `MemoryStream`, and the stream is disposed with the database.

## 6. Risks

- **The preview's cost is real but small.** A capture of every section plus an estimate of every item.
  The debounce and the cancellation keep a text field from running it per keystroke.
- **Two spells of one number.** The table total and the card strip are computed by different paths (a
  section render vs an item render); they are allowed to differ by a token, and the block says so.
- **`PromptAuditService` depends on the effective messages** (for the summary row), so it cannot answer
  before the chat has an agent context. It is chat-scoped for exactly that reason.
