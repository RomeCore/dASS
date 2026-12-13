# Token audit of the system prompt - specification

> Assembled from the design session on the token audit of the system prompt. Every decision below was put to the maintainer and answered; the alternatives that lost are recorded where the losing branch explains the winner.
>
> Status: nothing is implemented. The slices are in section 11.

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

Two channels, measured separately and never summed silently:

- **the header text**: what `PromptSectionExtensions.RenderHeader` produces for the anchored sections plus the summary checkpoint block the composer adds. This is the `SystemMessage`.
- **the tool definitions**: `SystemPromptSnapshot.Tools`, serialized into the `tools` array. Tools appear in the header text only as names when they are hidden (`<hidden-tools>`), so the tool cost is not part of the text and must not be attributed to the `Tools` section's text.
- **per-message prompt state**: anchor (once, at its message), deltas, stamps and notifications (each on the message that carries them). Measured, never added to the header.

## 5. Accuracy contract

- The estimator is `HeuristicTokenizer.Estimate` (`Utils/Language/`): 6.9% mean absolute percentage error against the median of 16 tokenizers, no vocabulary, no network, linear and allocation-free.
- The audit is an **estimate**, and is labelled as one. The measured usage that `ChatExecutionService` writes into `TokenCostViewModel` stays the only authoritative figure, and the two are never mixed in one number.
- The estimate is a **pure function of persisted text**. Consequently nothing is stored: an anchor's cost can be recomputed at any time from `PromptStateAnchorMessageData.Snapshot` and `anchor.Sections`, and two prompts are compared by counting both with the current estimator rather than by comparing numbers recorded under different estimators. This is why there is no `*MessageData` for the audit and no schema change.

## 6. Accounting identity

The numbers reconcile by construction, because all three are produced by the same code:

| Number | How it is produced |
|---|---|
| **section total** | the real renderer, on the real captured state |
| **item** | the same renderer, on a state holding that one item only (`SkillsSectionState { Items = [item], HiddenNames = [] }`) |
| **scaffolding** | section total minus the sum of its items |

A tool has no text renderer: its item cost is the serialized `FunctionTool` built from `SerializableToolDefinition.ToFunctionTool()`, the same call the composer makes for the `tools` array.

This is the reason not to introduce a per-item formatter that counts `Name`/`Description`/`Body` on its own: such a formatter duplicates the template, drifts from it, and makes the card and the section disagree. The single-item render needs no change to `IPromptSectionStateRenderer` at all - only a one-item state builder per addon kind.

Consequence to accept: a section whose template is not purely concatenative would break the identity. All eight existing section templates are concatenative; a new one must be checked against this when it is added.

## 7. The footprint ladder

Four rungs, in the order the card shows them. The icon denotes **what is in the prompt**, not the visibility setting.

| Rung | Icon | Text | Shown |
|---|---|---|---|
| hidden | `EyeOff` | nothing | only when the addon resolves to `Hidden` |
| name | `EyeOutline` | `<hidden_skills>` / `<hidden-tools>` entry | always |
| name + description | `Eye` | the item's own line/definition without body | **not for tools** |
| name + description + body | `EyePlus` | ... plus body | always |

Rules:

- The active rung is rendered in `TextSecondary`, the inactive rungs in `TextTertiary`; the icon follows the colour of its number. Opacity is never written literally - the role carries it.
- For tools the third rung does not exist: a tool is either in the `tools` array whole (name, description, schema) or announced by name. The schema is not separable from the description in any state the model ever sees.
- `InjectionMode != Default` does not create a fifth rung: it decides whether the body belongs to `Visible`. For a skill both `Eye` and `EyePlus` rows describe `Visible`, and the plus glyph is what distinguishes them.
- The icon set has no "half-open eye"; `EyeOutline` is the "less than a full eye" glyph.
- `Adaptive` is not a rung. The active rung is whatever it resolves to, and the fact that the addon is adaptive is shown as a small chip next to the visibility selector.

Body by kind:

| Kind | Body |
|---|---|
| `SkillInfo` | `BodyGetter(skill)` |
| `SubAgentInfo` | the `AGENT.md` body |
| `ToolInfo` | the argument schema (kept as its own rung above the description) |
| `LuaScriptInfo` | `Manuals`; the Lua code in `Body` never reaches the prompt |
| `TemplateInfo` | the template text |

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
- `AddonsCategoryEnabled == false` clears the whole set (`AddonSetCollectorBase.Reconcile`), so every rung of every card must render `0`. The category flag is not in `AddonCardContext` today and has to be passed in.

Rules:

- The chat-level pages are catalogues: `ChatToolSettings` and `ChatSkillSettings` are empty categories, the set lives on the agent, and `CanEdit` is `SetConfig is not null`. There is no per-chat visibility to resolve, so those cards show **declared** numbers and say so; the agent pages show **current**.
- The card recomputes on a change of `Change` and on a change of `PromptMode`; the list itself is cached until `Update()`, so a stale number after flipping a switch is a bug.
- `Adaptive` shows the resolved rung as active, plus the chip.

### 9.2 Prompt preview

One shared control, embedded in **both** `AgentPromptSettings` and `AgentContextSettings` (today only the prompt page has a preview, and it is a bare string).

Contents, in one place:

1. the prompt text;
2. a table with one line per section: `total`, of which `items` and `scaffolding`;
3. the tool definitions as their own line, not folded into the `Tools` section text.

Truth contract by mode:

| Mode | Shown |
|---|---|
| `Dynamic` | the live render |
| `Static` | `agent.Context.Snapshot`, with the existing refresh action next to it |
| `Hybrid` | the **effective anchor** - the same scan `PromptAnchoredSectionProcessor` makes: newest anchor of this agent in the raw history after the last enabled checkpoint, `MaxVisibleRounds` ignored |
| `Hybrid`, checkpoint newer than the anchor | no effective anchor: the live render plus "the anchor will be recreated on the next message" |

Additional obligations:

- The preview renders through `PromptContextBudget`, so a scriptable context that hangs or fails is a warning and an absent section, never a broken page; the render must not block the UI thread.
- The header render the preview performs is the same path the composer uses, so the preview cannot show a prompt the composer would not build.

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

- **Anchor** - the exact figure. The total comes from the stored `anchor.Snapshot`; the per-section breakdown re-renders the stored `anchor.Sections` with the sections of `anchor.AgentId`. When the re-rendered sum disagrees with the stored snapshot, the dialog says so ("the templates changed after this anchor was created") - that is the only case where the numbers are allowed to diverge, and it is caused by the renderer being current while the text is historical.
- **Deltas, stamps, notifications** - the stored `Snapshot` text plus its estimate. No breakdown: they are per-turn text, and there is nothing to break down.
- **Debug** - a stub **dialog with honest text**, not a disabled button: a grey button with no explanation reads as a defect in a running application.

Delta cost is deliberately absent from the preview: it is a per-turn quantity that depends on what changed since the last turn, so it cannot be honestly previewed. The preview says one line about it and points at the messages.

## 10. Seams

| Need | Seam |
|---|---|
| section total | `IPromptSectionStateRenderer<TState>.Render(state)` on the real state |
| item total | the same renderer on a one-item state; a small per-kind builder |
| tool total | `SerializableToolDefinition.ToFunctionTool()` plus serialization |
| effective visibility in a card | the chain of `AddonCardEnabledHiddenChange`, plus the category flag |
| preview host | a shared view model used by both settings pages |
| per-message inspection | `MessageExtension` |
| dialog | `DialogManager.ShowDialogAsync` with a view model |

No new service is required for the numbers: they are pure functions of objects the caller already holds. A chat-scoped service may appear later for the anchor breakdown (it needs the section providers), and only if the dialog cannot resolve them from `chat.Services` directly.

## 11. Plan

1. **Visibility enum** - done: `AddonVisibility`, resolution in `AddonSetCollectorBase`, frontmatter `visibility`, `VisibilityByDefault`, per-mode announcement in the three state providers, the card and group selectors, and the set-default selector on the skill, sub-agent and tool pages.
2. **Footprint core** - one-item state builders for skill, sub-agent and tool; the ladder computation; identity tests.
3. **Cards** - the four rows, colours and icons, recompute triggers, the declared/current distinction, the category flag.
4. **Preview** - the shared control in both pages, per-mode truth, the section table.
5. **Message extensions** - five classes, the anchor dialog, the three simple dialogs, the stub.
6. **Verification** - identity per section, frontmatter mapping, both theme variants, narrow window, a Hybrid chat with a stale anchor.

## 12. Verification

- The identity `Σ items + scaffolding == total` holds for every section kind, by test.
- A card's `current` equals the item's rendered contribution for the same agent, by test.
- `hidden: true` resolves to `Adaptive` and behaves as `Hidden = true` does today in both modes.
- `AddonsCategoryEnabled = false` renders `0` on every rung.
- Manual: both theme variants for the inactive/active colour roles; the narrow side panel; `EyePlus` availability in the referenced `Material.Icons` version (fallback `EyePlusOutline`).

## 13. Open risks

- **Renderer drift in the anchor dialog.** The stored sections are rendered by current code. The mismatch warning is the mitigation; it must not be silent.
- **Scriptable contexts in the preview.** A live render executes Lua and out-of-process contexts. The budget guard covers hangs, but the preview is a settings page and must stay responsive.
- **Template linearity.** The identity depends on the section templates staying concatenative.
- **`EyePlus` availability** in the pinned `Material.Icons` version.
- **`NameAnnounced` in every mode** adds tokens to the prompts of existing setups the moment an addon declares it; this is intended, and the audit is what makes it visible before the fact.
