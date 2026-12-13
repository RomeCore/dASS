# Prompt token audit - phases 2 and 3: footprints and cards

> Continues `spec.md` (the design authority) and the handoff `2026-12-13-prompt-token-audit-p1.md`
> (phase 1, the four-level visibility). Written after the grilling session of 2026-12-13 18:36-19:03,
> which re-decided the accounting and the payload of the addon sections.
>
> Status: phases 2 and 3 implemented in this effort; phases 4 (prompt preview) and 5 (message extensions) are
> not started. See section 7 for what the implementation added to this plan.

## 1. What changed in the design

The spec's §6 identity was arithmetically broken: it defined an item's cost as a render of a
one-item state, and `scaffolding` as `total - sum(items)`. A one-item render contains the section
wrapper and the instruction paragraph, so the sum counted the shared scaffolding once per item and
`scaffolding` came out negative for any section with more than one item (ten skills of 100 tokens
under a 45-token wrapper produce `1045 - 1450 = -405`). The identity still passed its test, because
`scaffolding` was derived from `total` and not measured - an invariant that cannot fail.

The fix is to stop deriving an item's cost from a one-item **section** render and to render the
item **alone**, through its own template. The section templates stop carrying the per-item grammar:
the renderer renders every item and every announced name on its own, and hands the section a list
of finished strings.

## 2. Decisions settled in the session

| # | Decision |
|---|---|
| 1 | A tool's cost is estimated by `HeuristicTokenizer` over `<function><name>…</name><description>…</description><parameters>JSON-schema</parameters></function>`, not over the JSON `tools` array and not through `SerializableToolDefinition` |
| 2 | An addon's cost is the estimate of that addon's own render through its `*_definition` template; `scaffolding = total - sum(items) - sum(names)` |
| 3 | `skills_system_section` and `sub_agents_system_section` receive already-rendered item strings; the `<*_by_name>` lists receive already-rendered name lines. Tools do not: their definition text never reaches the prompt |
| 4 | Ladder rows per kind: skill 4, sub-agent 3, tool 3 - only the rungs that exist, no dashes and no zeros for the rest |
| 5 | `tool_definition` is a template even though nothing renders it into the prompt, so the counted form lives in one place |
| 6 | Scope of this effort: phases 2 and 3. No preview, no message extensions |
| 7 | Chat-level pages are catalogues: numbers only, no current rung, `Adaptive` binds to nothing there |
| 8 | The footprint strip is one row of columns, in the card header area (an inline block, right below the chips) |
| 9 | A group card shows one summed number, on agent pages only; in a chat catalogue it shows none |
| 10 | `AddonsCategoryEnabled == false` needs no special handling: the list already reads as disabled |
| 11 | A disabled addon is absent from the prompt whatever its visibility says: its current rung is the `EyeOff` cell, it costs 0, and a group sum skips it. Its other rungs keep their numbers - they answer "what if I enabled it at this rung" |

## 3. Amendments to the spec

Applied to `spec.md` in the same commit:

- **§6** - the item is a render of the per-item template, not of a one-item section state; `scaffolding`
  subtracts the announced names as well; the identity holds by construction and the tested invariant is
  `scaffolding >= 0` plus `sum(items) + sum(names) <= total`.
- **§7** - the ladder is per kind: skill has `hidden / name / name+description / name+description+body`,
  a sub-agent and a tool have no body rung (the sub-agent section never renders `AGENT.md`; a tool is
  either the whole definition or a name).
- **§9.1** - chat catalogues have no current rung; the group card sums current rungs on agent pages
  only; the category flag is not passed into the card context.
- **§11** - phase 2 and 3 restated as below.
- **§12** - the verification list follows the new identity.

## 4. Phase 2 - footprint core

### 4.1 Templates

| File | Change |
|---|---|
| `Prompting/Resources/sections/skills.llt` | `skill_definition` template (already written in the worktree by the maintainer); `skills_system_section` iterates finished strings (`@skill`) |
| `Prompting/Resources/sections/sub_agents.llt` | new `sub_agent_definition` (`<sub_agent><name/><description/></sub_agent>`); the section iterates finished strings |
| `Prompting/Resources/sections/addon_items.llt` | new file, `addon_by_name_line` = `` - `@name` `` - shared by the three `<*_by_name>` lists |
| `Prompting/Resources/sections/tools.llt` | new `tool_definition` (`<function>…</function>`), counting only; the by-name list iterates finished strings |

Every `.llt` under `Prompting/Resources` is embedded and loaded into the app template library, so a
new file needs no registration.

The delta templates keep their own inlined blocks: deltas are never measured and their grammar
changes per branch, so a fragment template would not fit them.

### 4.2 Renderers

- `SkillsStateRenderer` and `SubAgentsStateRenderer` render each `*Item` through its
  `*_definition` template (`new { skill = item }` / `new { sub_agent = item }`) and pass the strings
  to the section template; `HiddenNames` go through `addon_by_name_line` the same way.
- `ToolsStateRenderer` keeps building `SerializableToolDefinition` for the `tools` array and only
  renders its announced names through `addon_by_name_line`.

### 4.3 Item factories

One pure static per kind, so the provider and the footprint share the shaping:

```csharp
static SkillItem Create(SkillInfo addon, SkillInjectionMode injectionMode);
static SubAgentItem Create(SubAgentInfo addon);
static ToolItem Create(ToolInfo addon);
```

The provider passes the clone it already holds (its `InjectionMode` is effective); a card passes
`Change?.InjectionMode ?? Addon.InjectionMode`.

### 4.4 Rung resolution

`Prompting/AddonPromptVisibility.cs` - the one place that turns a setting into what the prompt does:

```csharp
static AddonVisibility For(AddonVisibility visibility, PromptContextMode mode)
    => Adaptive -> Hybrid ? NameAnnounced : Hidden; NameAnnounced, Hidden unchanged; Visible default.
```

The three state providers switch on its three-value result instead of repeating the `Adaptive when`
branch, and the cards use it to pick the current rung.

### 4.5 Footprint

`Prompting/Footprints/`:

| Type | Content |
|---|---|
| `AddonPromptRung` | `Hidden`, `Name`, `Description`, `Body` - cumulative, "what the prompt contains" |
| `AddonFootprintEntry` | `Rung` + `Tokens` |
| `AddonFootprintSection` | `Total`, `Items`, `Names`, `Scaffolding` + `Compute(sectionText, itemTexts, nameTexts)` where the last three are estimates and `Scaffolding` is the residual |
| `AddonFootprintService` | `[ChatService]`, takes `ITemplateLibraryAccessor`, answers `ForSkill(addon, injectionMode)`, `ForSubAgent(addon)`, `ForTool(addon)` |

Every row is the same template rendered on a modified item - `Hidden` is the constant `0`, `Name` is
the name line, `Description` is the item with its body dropped, `Body` is the real item. A skill whose
injection mode is `Default` has no body by construction, so its last two rows are equal; that is the
answer, not a special case.

### 4.6 Tests

- Rows are non-decreasing; `Hidden` is `0`; `Name` is `> 0`.
- A `Default` skill has `Description == Body`; a `Full` skill has `Body > Description`.
- `AddonFootprintSection`: `Items + Names + Scaffolding == Total`, `Scaffolding >= 0`.
- `AddonPromptVisibility.For`: the four settings times the three modes.
- Rendered integration check: the skills section of a two-skill state, where `Scaffolding` must be
  positive and the two item rows must sum to no more than `Total`.

## 5. Phase 3 - cards

### 5.1 The strip

`Addons/MVVM/Elements/AddonCardFootprintView.axaml` + `AddonCardFootprintViewModel`: one row, one
column per rung, `VisualIcon` + `≈N`; the current column in `TextSecondary`, the others in
`TextTertiary`; a tooltip per column naming the rung and saying the number is an estimate.

It is added as an inline `AddonCardBlock`, which already renders right below the chips: no new card
element category, no `AddonCardView.axaml` change.

### 5.2 Wiring

- `AddonCardContext` gains `ChatAgentDescriptor? Agent` - `null` on the chat-level pages, which is
  exactly what distinguishes a catalogue from an agent page. The agent settings view models pass it.
- A base helper `AddFootprintBlock(elements, viewModel)` in `AddonCardFactoryBase`; the skill,
  sub-agent and tool factories fill it from `AddonFootprintService` and the resolved rung.
- Recompute on `Change` (visibility, injection mode, body), on `SetConfig.VisibilityByDefault`, on
  `Agent.Context.PromptMode` and on the list's `Update()`. A stale number after a click is a bug.
- Group card: `AddonCardGroupFootprintChange` sums the current rung of the visible children; on a card
  without an agent it adds nothing.

### 5.3 Localization

New keys under `card.footprint.*` in `iv/card.loc` and `ru-RU/card.loc`: the rung names, the estimate
hint and the group total.

## 6. Verification

- `dotnet build src/LLMDesktopAssistant/LLMDesktopAssistant.csproj`
- `dotnet build src/LLMDesktopAssistant.Desktop/...csproj -p:UseArtifactsOutput=true -p:ArtifactsPath=%TEMP%/dass-temp-build`
- `dotnet test tests/LLMDesktopAssistant.Tests`
- Manual: a skill card in `Dynamic` and in `Hybrid` (the `Adaptive` chip and the rung move), a tool
  card (3 columns), a sub-agent card (3 columns), a chat catalogue (numbers, no highlight), a group
  card on both pages, both themes.

## 7. Deviations taken while implementing

- `AddonFragments` is a chat-scoped service (`[ChatService]`), not a static class: the template library is a
  dependency, and passing it through every call only repeated it seven times.
- The template contexts are explicit anonymous projections (`new { skill = Project(item) }`). The LLT accessor
  resolves a key by its exact name, so a `SkillItem` member `Name` is invisible to `@skill.name` -- the
  projection is where the snake-case shape lives, and it cannot be skipped.
- The strip is an inline `AddonCardBlock`, so `AddonCardView.axaml` is untouched; the group card needed a new
  `AddGroupBlocks` hook in `AddonCardFactoryBase`, because `CreateGroup` never collected blocks before.
- `AddonCardContext.Agent` and `AddonGroupCardContext.Agent` carry the agent into the card; the group context
  gets it from `AddonListViewModel`, which already holds it.
- The group cell uses the `Sigma` glyph through an icon override: a sum is not a rung, so it must not borrow an
  eye.
- The cell tooltips are formatted at refresh time (`Locale.Format` with the number), so a strip only re-reads
  them when its numbers change.

## 8. Risks

- **The counted tool form is our invention.** The number measures `<function>…</function>`, not the
  request body, and editing `tool_definition` changes every tool's number.
- **Per-item estimates do not add up to the section estimate exactly.** The estimator rounds per call
  and picks the Latin bucket per text, so a fragment can be priced in a different bucket than the whole
  section. The residual is absorbed by `Scaffolding`, which is why the tested invariant is
  `>= 0`, not exactness.
- **`@foreach` whitespace.** The section adds its own indentation around each finished string; that
  belongs to the scaffolding and is why a fragment's estimate is not byte-identical to its slice of
  the section.
- **`EyePlus` availability** in the pinned `Material.Icons` - fall back to `EyePlusOutline`.
