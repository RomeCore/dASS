# Token audit of the system prompt - specification

> Assembled from the design session on the token audit of the system prompt. Every decision below was put to the maintainer and answered; the alternatives that lost are recorded where the losing branch explains the winner.
>
> Status: phases 1-3 implemented, 4 and 5 in progress. The slices are in section 11; the decisions of each work session are in its `plan-*.md`.

## 1. Goal

Make the token cost of the system prompt visible where it is authored, so that a prompt is tuned against a number instead of a guess.

The audit answers three questions, in this order of importance:

- **What does this agent's prompt cost, section by section?** The number has to reconcile with the text that is actually sent, otherwise nobody trusts it.
- **What would this addon cost at each visibility level?** The author flips a switch and sees the delta before committing to it.
- **What did this particular turn spend on prompt state?** The anchor and the announcements it carried are the per-turn spend in `Hybrid`, and they are invisible today.

The primary consumer is the person editing the agent. The chat surfaces are consequences of the same computation, not a second feature.

## 2. Scope and non-goals

In scope:

- the system prompt text rendered by the anchored SCM sections;
- the tool definitions sent as the `tools` array (name, description, argument schema);
- per-addon breakdown of both, and the scaffolding a section adds around its items;
- the four-level addon visibility that the breakdown is expressed in;
- the prompt preview in the agent prompt and agent context settings;
- the per-message inspection of the prompt state a message carried.

Out of scope, deliberately:

- conversation history, tool results and message attachments - they have their own measured cost in `TokenCostViewModel`;
- storing the audit anywhere (see section 5);
- delta cost inside the preview (see section 9.3);
- prompt contexts, hooks and slash commands as ladder-bearing addons - none of them is announced in the system prompt;
- `MemoryBlock` - declared but reserved, untouched;
- the general "all additional data" debug dialog - a stub for now (section 9.3).

## 3. Terms

| Term | Meaning |
|---|---|
| **footprint** | The estimated token cost of one item's contribution to the prompt. |
| **rung** | One level of the footprint ladder: hidden, name, name + description, name + description + body. |
| **scaffolding** (обвязка) | The text a section emits that belongs to no item: instruction paragraphs, wrappers, separators. |
| **declared** | The value the addon carries itself (`Hidden`, `InjectionMode` from frontmatter). |
| **effective** | The value after the agent's set configuration, category flag and prompt mode are applied. |
| **effective anchor** | The `PromptStateAnchorMessageData` the composer would use: the newest anchor of the agent in the raw history after the last enabled checkpoint, with rebaseline pending when a newer checkpoint exists. |
| **current** | The rung the item resolves to for one agent, i.e. the number the prompt actually pays. |

## 4. What counts as "the prompt"

The system prompt is the text **plus** the tools: both are what the model reads, so both are counted, and the total of the audit is their sum. Inside that, the channels stay distinguishable:

- **the header text**: what `PromptSectionExtensions.RenderHeader` produces for the anchored sections. This is the `SystemMessage`.
- **the summary checkpoint block**: the composer sends it as a *separate* user message right after the system message, never folded into it. It is prompt state all the same, so the audit gives it a row of its own and adds it to the total.
- **the tool definitions**: `SystemPromptSnapshot.Tools`, serialized into the `tools` array. They are not in the header text, but they are part of the system prompt all the same: the `Tools` section counts them as its items and reports them in its own total, so the table adds up and no number sits outside the whole.
- **per-message prompt state**: anchor (once, at its message), deltas, stamps and notifications (each on the message that carries them). Measured, never added to the header.

## 5. Accuracy contract

- The estimator is `HeuristicTokenizer.Estimate` (`Utils/Language/`): 6.9% mean absolute percentage error against the median of 16 tokenizers, no vocabulary, no network, linear and allocation-free.
- The audit is an **estimate**, and is labelled as one. The measured usage that `ChatExecutionService` writes into `TokenCostViewModel` stays the only authoritative figure, and the two are never mixed in one number.
- The estimate is a **pure function of persisted text**. Consequently nothing is stored: an anchor's cost can be recomputed at any time from `PromptStateAnchorMessageData.Snapshot` and `anchor.Sections`, and two prompts are compared by counting both with the current estimator rather than by comparing numbers recorded under different estimators. This is why there is no `*MessageData` for the audit and no schema change.

## 6. Accounting identity

An addon is rendered alone, through its own `*_definition` template, and the section template
receives finished strings. The section templates therefore no longer own the per-item grammar: the
renderer renders every item and every announced name on its own, and hands the section a list.

| Number | How it is produced |
|---|---|
| **section total** | the real section renderer, on the real captured state |
| **item** | the estimate of that item's own render through its `*_definition` template |
| **name** | the estimate of `addon_by_name_line` for that addon |
| **scaffolding** | section total minus the sum of its items minus the sum of its names |

A tool has no section text: its cost is the estimate of `tool_definition`, our own canonical form
(`<function><name/><description/><parameters/></function>`), which is never sent to a model. The
number therefore measures that form, not the `tools` array of the request.

An earlier revision derived an item's cost from a render of a one-item state and subtracted it from
the total. That is wrong: a one-item render contains the section wrapper and the instruction
paragraph, so the sum counts the shared scaffolding once per item and the residual goes negative for
any section with more than one item. Rendering the item alone is what keeps the arithmetic honest.

The identity `sum(items) + sum(names) + scaffolding == total` therefore holds by construction, since
`scaffolding` is the residual. What is worth testing is what the construction could still get wrong:
`scaffolding >= 0`, the sum not exceeding the total, and the per-kind ladder being monotone. The
remaining gap between a fragment's estimate and its slice of the section (per-call rounding, the
Latin bucket being chosen per text, the indentation `@foreach` adds) lands in the residual and is the
reason not to expect exactness.

## 7. The footprint ladder

Four rungs, in the order the card shows them. The icon denotes **what is in the prompt**, not the visibility setting.

| Rung | Icon | Text | Shown |
|---|---|---|---|
| hidden | `EyeOff` | nothing | only when the addon resolves to `Hidden` |
| name | `EyeOutline` | `<hidden_skills>` / `<hidden-tools>` entry | always |
| name + description | `Eye` | the item's own line/definition without body | skills and sub-agents only |
| name + description + body | `EyePlus` | ... plus body | skills only |

Rules:

- The active rung is rendered in `TextSecondary`, the inactive rungs in `TextTertiary`; the icon follows the colour of its number. Opacity is never written literally - the role carries it.
- For tools the third rung does not exist: a tool is either in the `tools` array whole (name, description, schema) or announced by name. The schema is not separable from the description in any state the model ever sees.
- `InjectionMode != Default` does not create a fifth rung: it decides whether the body belongs to `Visible`. For a skill both `Eye` and `EyePlus` rows describe `Visible`, and the plus glyph is what distinguishes them.
- The icon set has no "half-open eye"; `EyeOutline` is the "less than a full eye" glyph.
- `Adaptive` is not a rung. The active rung is whatever it resolves to, and the fact that the addon is adaptive is shown as a small chip next to the visibility selector.

Body by kind:

| Kind | Body |
|---|---|
| `SkillInfo` | `BodyGetter(skill)`, present only when `InjectionMode != Default` |
| `SubAgentInfo` | none - the section renders the name and the description, and `AGENT.md` reaches the model only after the sub-agent is called |
| `ToolInfo` | the argument schema, and it is never separated from the description (a tool is either the whole definition or a name) |
| `LuaScriptInfo` | `Manuals`; the Lua code in `Body` never reaches the prompt |
| `TemplateInfo` | the template text |

A skill whose injection mode is `Default` has no body by construction, so its last two rungs are
equal. That is the answer, not a special case to hide.

## 8. Four-level addon visibility

`bool? AddonChangedBase.Hidden` becomes `AddonVisibility? Visibility`; the change override and the set default follow it (`AddonChangeBase.Visibility`, `AddonSetConfigurationBase.VisibilityByDefault`). The value stays nullable because "not declared" is a third state the resolution chain needs:

```csharp
public enum AddonVisibility
{
	Visible = 0,
	NameAnnounced,
	Hidden,
	Adaptive
}
```

Resolution:

| Setting | `Dynamic` / `Static` | `Hybrid` |
|---|---|---|
| `Visible` | listed in full | listed in full |
| `NameAnnounced` | announced by name | announced by name |
| `Hidden` | nothing | nothing |
| `Adaptive` | nothing | announced by name |

- `Adaptive` is what today's `Hidden = true` does, named. `NameAnnounced` and `Hidden` are new states; `Hidden` was unreachable before.
- Announcement is prompt text, not a UI state: a `NameAnnounced` addon costs tokens in every mode. The state providers decide per mode (`SkillsStateProvider`, `ToolsStateProvider`, `SubAgentsStateProvider`): `Visible` fills the item list, `NameAnnounced` always fills the announced names, `Adaptive` fills them only in `Hybrid`, `Hidden` fills neither.
- `IsFixed` keeps forcing `Visible`; a fixed addon cannot be announced or hidden.
- `AddonSetConfigurationBase.HiddenByDefault` becomes `VisibilityByDefault` of the same enum, with the old `true` mapping to `Adaptive`.
- Frontmatter gains `visibility:` (`visible`, `name-announced`, `hidden`, `adaptive`, parsed by the same enum reader that handles `kind` and `injection-mode`). `hidden: true` parses to `Adaptive` and is read only when `visibility` is absent.
- **No migration.** Existing stored values are not converted; the maintainer accepted the loss because there are no users. Nothing on disk uses `hidden: true` today (checked in `.agents` and `.llmassist`), so the shipped packs do not change behaviour.

## 9. Surfaces

### 9.1 Addon cards

One row per rung, under the existing card elements. The numbers are a function of `(addon, effective set configuration, category flag, prompt mode)`, and the card already has the first three:

- the addon comes from `IAddonSetCollector.GetAvailableAddons()`, so its `Hidden`/`InjectionMode` are declared, not effective;
- the effective value is resolved exactly as `AddonCardEnabledHiddenChange` already does it: `Change?.Visibility ?? Addon.Visibility ?? SetConfig?.VisibilityByDefault`, which is the same chain `AddonSetCollectorBase` applies on the clone;
- `AddonsCategoryEnabled == false` needs nothing from the card: the list already reads as disabled, so the card renders its ordinary numbers.

Rules:

- The chat-level pages are catalogues: `ChatToolSettings` and `ChatSkillSettings` are empty categories, the set lives on the agent, and `CanEdit` is `SetConfig is not null`. They have no agent, hence no prompt mode and no current rung: those cards show the ladder's numbers and highlight nothing, and an `Adaptive` addon binds to no rung at all. The agent pages show **current**, resolved through `AddonPromptVisibility`.
- A group card sums the current rung of its visible children, and only on an agent page. In a chat catalogue it shows no number: a partial sum reads as a complete one.
- A disabled addon is absent from the prompt whatever its visibility says: its current rung is `hidden` and it costs nothing, so a group sum skips it. The other rungs keep their numbers - they answer "what would this cost if it were enabled at this rung".
- The card recomputes on a change of `Change` and on a change of `PromptMode`; the list itself is cached until `Update()`, so a stale number after flipping a switch is a bug.
- `Adaptive` shows the resolved rung as active, plus the chip.

### 9.2 Prompt preview

One shared control, embedded in **both** `AgentPromptSettings` and `AgentContextSettings` (today only the prompt page has a preview, and it is a bare string).

Contents, in one place:

1. the prompt text;
2. a pie of the sections, with the legend repeating the names and the shares;
3. a table with one line per section: `total`, of which `items` and `names`, the rest being `scaffolding`;
4. a row for the summary checkpoint block, when one is in force.

**The total is one number: the sum of the rows**, and the rows carry everything the request sends - the text of every section, the summary block and the tool definitions (which the tools section counts as its items). The system prompt is the text plus the tools, so nothing is reported apart from the whole.

Section names come from the prompt-context addon itself (`PromptContextInfo.NameKey`), never from a table of discriminators: a scriptable section has no entry in such a table, and the addon already carries its localized key.

Truth contract by mode:

| Mode | Shown |
|---|---|
| `Dynamic` | the live render |
| `Static` | `agent.Context.Snapshot`, with the existing refresh action next to it; the table has a single row, because a frozen snapshot keeps no section states. With no snapshot yet the block says it will be created on the first request |
| `Hybrid` | the **effective anchor** - the same scan `PromptAnchoredSectionProcessor` makes: newest anchor of this agent in the raw history after the last enabled checkpoint, `MaxVisibleRounds` ignored |
| `Hybrid`, checkpoint newer than the anchor | no effective anchor: the live render plus "the anchor will be recreated on the next message" |
| `Hybrid` | the stored text stays the text (it is what was sent) and its estimate is the total; the table re-renders the stored section states, so it describes today's sections |

Additional obligations:

- **The scan is read-only.** The preview locates the anchor through a pure query, never by calling the processor: a settings page must not create deltas on a pending message or pin a new anchor.
- **The render stays sync; the capture is guarded.** `RenderState` is a pure function of the stored state - that is what makes an anchor reproducible. The timeout wraps `CaptureStateAsync` (per section, with the same ceiling as a scriptable context), and a section that does not answer becomes a warning row, never a broken page. The work runs off the UI thread and a newer request cancels the older one.
- The header the preview builds is merged by the same rule the composer uses (`PromptSectionExtensions.MergeHeader`), so the preview cannot show a prompt the composer would not build.

### 9.3 Message extensions

Five `MessageExtension` classes (`UIExtensions/MessageExtensions/`), which is the existing seam: reflected by `[MessageExtension(Targets = ...)]`, instantiated through `chat.Services`, ordered by `Order`, one icon each.

| Extension | Icon | Visible when |
|---|---|---|
| anchor footprints | `Anchor` | the message carries `PromptStateAnchorMessageData` |
| deltas | `Delta` | the message carries `PromptStateDeltaMessageData` |
| stamps | `BookmarkOutline` | the message carries `PromptSupersedeStampMessageData` |
| notifications | `BellOutline` | the message carries `PromptNotificationMessageData` |
| all additional data (debug) | `BugOutline` | always |

Dialogs:

- **Anchor** - the exact figure. The total comes from the stored `anchor.Snapshot`; the per-section breakdown re-renders the stored `anchor.Sections` with the sections of `anchor.AgentId`. The two are never compared: an anchor is historical by definition, so after any edit of an addon or a template the re-render differs from the frozen text as the normal state, and a warning about it would fire on every anchor older than the last edit. The status line says which is which and nothing is announced.
- **Deltas and notifications** - the stored `Snapshot` text plus its estimate. No breakdown: they are per-turn text, and there is nothing to break down.
- **Stamps** - the message carries no shared snapshot: each `PromptSupersedeStampBase` has its own `Snapshot`, so the dialog lists the stamps with one text and one estimate each.
- **Debug** - a stub **dialog with honest content**, not a disabled button: a grey button with no explanation reads as a defect in a running application. It lists the additional-data types the message carries and says the full viewer is not written yet.

Delta cost is deliberately absent from the preview: it is a per-turn quantity that depends on what changed since the last turn, so it cannot be honestly previewed. The preview says one line about it and points at the messages.

## 10. Seams

| Need | Seam |
|---|---|
| section total | `IPromptSectionStateRenderer<TState>.Render(state)` on the real state |
| section name | `PromptContextInfo.NameKey` - the addon names itself |
| item and name totals | the section's own fragments: `AddonFragments` renders each item and each name line, and the renderer hands the section the same strings (§6) |
| section accounting | `IPromptSectionAccountant.Account(state)`; a section without a footprint provider reports its total only |
| effective anchor, read-only | `PromptAnchorLocator.Locate(agent)` - a pure query, shared with the processor that writes |
| header merge | `PromptSectionExtensions.MergeHeader` - the same rule the composer runs |
| per-mode report | `PromptAuditService`, chat-scoped: live, static snapshot or stored anchor |
| effective visibility in a card | the chain of `AddonCardEnabledHiddenChange`, plus the category flag |
| preview host | a shared view model used by both settings pages |
| per-message inspection | `MessageExtension` |
| dialog | `DialogManager.ShowDialogAsync` with a view model |

The audit service exists because two surfaces ask the same question (the preview and the anchor dialog) and the answer depends on the prompt mode, the effective messages and the anchor scan - none of which a view model should own.

## 11. Plan

1. **Visibility enum** - done: `AddonVisibility`, resolution in `AddonSetCollectorBase`, frontmatter `visibility`, `VisibilityByDefault`, per-mode announcement in the three state providers, the card and group selectors, and the set-default selector on the skill, sub-agent and tool pages.
2. **Footprint core** - `*_definition` and `addon_by_name_line` templates, the sections taking finished strings, per-kind item factories, `AddonPromptVisibility`, the rung computation, `PromptSectionFootprint`, and the tests of §12.
3. **Cards** - the strip of rung columns, colours and icons, recompute triggers, the current rung on agent pages and none in a catalogue, the group sum.
4. **Preview** - the read-only anchor locator, the async capture guard, `PromptSectionExtensions.MergeHeader`, `IPromptSectionAccountant` per addon section, `PromptAuditService`, and the shared control in both pages with per-mode truth and the section table.
5. **Message extensions** - five classes, the anchor dialog reusing `PromptAuditService`, the three simple dialogs, the stub.
6. **Verification** - identity per section, frontmatter mapping, both theme variants, narrow window, a Hybrid chat with a stale anchor.

## 12. Verification

- `Σ items + Σ names + scaffolding == total` holds by construction; by test, `scaffolding >= 0` and the sum does not exceed the total, for every section kind.
- A card's `current` equals the item's rendered contribution for the same agent, by test.
- `hidden: true` resolves to `Adaptive` and behaves as `Hidden = true` does today in both modes.
- A disabled addon highlights the `EyeOff` cell and contributes 0 to a group sum.
- The locator returns the anchor the processor would reuse and writes nothing - asserted on the additional data of every message before and after.
- A section's `Account` total equals the estimate of its own render, and the tools section counts its definitions as items, so the row still reconciles.
- The report's total equals the sum of its rows, and the pie has one slice per non-empty row.
- The preview's text equals the header the composer would send in `Dynamic`, and the stored `anchor.Snapshot.Text` in `Hybrid`. The anchor's rows come from re-rendering the stored states, and its total is the sum of those rows.
- The summary row exists exactly when the effective context carries an enabled summary checkpoint.
- Manual: both theme variants for the inactive/active colour roles; the narrow side panel; `EyePlus` availability in the referenced `Material.Icons` version (fallback `EyePlusOutline`).

## 13. Open risks

- **The anchor's rows are a re-render.** They describe today's sections, not the frozen bytes. That is accepted and announced in the status line rather than flagged: comparing the two arithmetically cannot work (per-fragment estimates never add up to the whole) and comparing bytes would fire on every anchor older than the last addon edit.
- **A scriptable anchored section is coming.** Nothing executes a script in the header today (scriptable contexts are live-tail and supersede, and both land on messages), so the preview needs no script sandbox. The seam that keeps it that way is the invariant "`RenderState` is a pure function of the stored state": a script, once sections become scriptable, must run at capture and leave its text in the state, or the anchor stops being reproducible.
- **`Static` has no per-section breakdown.** The frozen snapshot is `SystemPromptSnapshot` (text and tools) and keeps no section states, so its table is a single row. Giving it a breakdown means persisting polymorphic section states in agent settings - the same shape the anchor already persists in message additional data - and is deliberately deferred.
- **A long capture leaves the preview behind the composer.** The composer does not guard `CaptureStateAsync` today; adding the guard there changes what a hanging section does to a prompt (it would vanish silently), so it arrives together with scriptable anchored sections and their notification.
- **Template linearity.** The identity depends on the section templates staying concatenative.
- **`EyePlus` availability** in the pinned `Material.Icons` version.
- **`NameAnnounced` in every mode** adds tokens to the prompts of existing setups the moment an addon declares it; this is intended, and the audit is what makes it visible before the fact.
