---
name: native-tool-authoring
description: Write, change or migrate a dASS native tool - the C# ToolModule in src/LLMDesktopAssistant/Tools/Implementations or the Desktop ToolModules folder - keeping its descriptor, its capability methods and its card honest about what it does. Use when adding a tool in C#, when a tool has no icon or no status, when moving a tool off the deprecated preview, when its behaviours or its confirmation look wrong, or when the user asks how a native tool is shaped. Not for scriptable tools (a file in tools/) - that is tool-authoring.
---

# Native tool authoring (dASS)

A native tool is a C# `ToolModule` that registers `ToolInitializationInfo` entries. It is not one method: it is a **descriptor** plus the **capabilities** that descriptor carries. The descriptor is a contract with three different readers, and each one breaks silently when the contract drifts:

| Reader | Reads | Breaks as |
|---|---|---|
| the model | name, description, argument schema | calls the tool wrong, or never calls it |
| the user | the card icon, the status line, the confirmation panel | cannot tell what the call will do, or does not look |
| the gate | behaviours, specifiers, sync keys | asks for the wrong permission, or does not ask |

The reference tool is `fs-delete_file` in `src/LLMDesktopAssistant/Tools/Implementations/Filesystem/FilesystemToolModule.cs`. Read it before writing anything: it carries the icon, the shared streaming/recomputer delegate, the behaviour derivation and the main executor that is the only source of the outcome.

## The model

1. **Only `Main` is mandatory.** Every other capability is optional, and its absence is a statement: no `Recomputer` means the declared behaviour is the whole truth, no `SyncAnalyzer` means the static keys are enough.
2. **`Main` is the only writer of `ResultContent`.** That text is model-facing: English hardcode, Markdown, `UseMarkdown` where it helps. A prediction is never a result.
3. **Errors belong to execution.** An argument that cannot work is reported by `Main` after the gate, not short-circuited before it. A premise checked before confirmation is stale by the time the tool runs: hooks, the advisor and the user can edit the arguments in between.
4. **The status is user-facing.** It exists to show, at a glance, the argument that matters (a path, a pattern, what a command means) and the state of the call. It is InlineMarkup, not Markdown: see **Status markup** for the whole grammar. The words come from `tool.status.*`, every interpolated value goes through `MarkupEscape()`, and a shell script does not live here.
5. **`Recomputer` is the prediction stage.** It runs on every argument change and at every stage boundary, so the card and the confirmation always show the current guess: status, `ExpectedBehaviour`, and visual data. It sets the behaviours even when the gate no longer needs them (the policy has already decided) - the card must still reflect what the executor is about to do. It must never throw: an exception kills the invocation before the confirmation it was meant to describe.
6. **`Streaming` is the cheap pass.** It runs on partial arguments, so it does no I/O, sets no behaviours and builds no visual data. It only states what the camera can already see.
7. **Behaviours have two owners.** `PossibleBehaviour` is the envelope the card offers to auto-approve or disallow; it drives no gate. `DefaultExpectedBehaviour` is the value used when nothing computed one. A recomputer derives the resolved set from `ctx.DeclaredBehaviour` with `With`/`Without`, never from `ToolBehaviour.None`.
8. **One delegate may serve several capabilities.** Declare a `ToolMethodCapability` parameter and return `object`; the binder passes the capability it is invoking and unwraps the value by it.
9. **UI data is chat data.** `ctx.Call.AddAdditionalData(part)` is the only way in, it is respected only for a chat `ToolCall` while `ctx.RunningInUi`, and a task projects only a native attachment. Reuse the instance through `ctx.SharedContext` so streaming and recompute update one control instead of creating two.
10. **`Preview` is deprecated.** Do not add one. Remove one when you touch the tool: its behaviours go to the recomputer, its errors to `Main`, its `InitializedDecisions` to `ctx.InitializedDecisions`.
11. **A tool name is a key**, not a label: settings overrides, memorized consents and the model's own history all reference it. Renaming is a migration, not a find-and-replace.

## Order of execution

`ChatToolOrchestrator` runs the stages in this order, and each one is a place your code may be called:

| Stage | Your code |
|---|---|
| initialize | the descriptor's `Icon` becomes the call's initial status icon |
| streaming | `Streaming`, possibly many times, on partial arguments |
| pre-hook, validation | - |
| recompute | `Recomputer` (skipped while `ArgumentsChanged` is false) |
| preview | `Preview`, deprecated |
| recompute, then policy | `Recomputer`, then the gate reads `ctx.Call.ExpectedBehaviour` |
| recompute, then confirmation | `Recomputer`, then the consent panel |
| recompute, then execution | `Recomputer`, then `Main` |
| settlement | your result content reaches the model |

## Capabilities

| Slot in `ToolInitializationInfo` | Capability | Return | Notes |
|---|---|---|---|
| `Executor` | `Main` | `ToolExecutionResult`, `ToolResult`, `string`, `void` (each `Task<>` too) | required; the work and the outcome |
| `StreamingAnalyzer` | `Streaming` | `StreamingToolAnalysisResult` | partial arguments, no `CancellationToken`, no I/O |
| `Recomputer` | `Recomputer` | `void` / `Task` | writes into `ctx.Call`; no return needed |
| `SpecifierAnalyzer` | `Specifier` | `SpecifierMatchResult` | handwritten only when a rule must see something the raw argument does not show |
| `SyncAnalyzer` | `Sync` | `IReadOnlyList<ToolSyncKey>` | per-invocation keys; static keys live on the descriptor |
| `Approval` | `Approval` | `ToolApprovalContext` | only with `InitializedDecisions`; the tool decides its own Ask/Disallow |
| `PreviewExecutor` | `Preview` | `PreviewToolExecutionResult` | deprecated, do not add |

Any slot may instead return `object`, which is how one method serves two capabilities:

```csharp
private object? AnalyzeDeleteFile(ToolMethodCapability capability, IToolExecutionContext context,
	string? path)
{
	var title = $"**{(path ?? "?").MarkupEscape()}**";

	if (capability == ToolMethodCapability.Streaming)
	{
		context.Call.SetStatusTitle(title);
		return StreamingToolAnalysisResult.Continue;
	}
	...
	return null;
}
```

## Parameter slots

The binder recognises these by type or attribute; everything else is a JSON argument, named by the parameter name and described by the main method's signature.

| Slot | Allowed | Notes |
|---|---|---|
| `IToolExecutionContext` | once | the invocation; `ctx.Call`, `ctx.Services`, `ctx.SharedContext`, `ctx.RunningInUi` |
| `IToolCall` | once | shorthand when a method only needs the call |
| `ToolMethodCapability` | once | which capability is invoking this method |
| `[OriginalArgs] JsonNode` | once | the raw argument node |
| `[SharedContext] T` | once | the tool's own channel between stages; an `out` parameter writes back |
| `CancellationToken` | once | not in `Streaming`, `Specifier` or `Sync` - they are synchronous |
| `Specifier` | specifier only | the rule being analysed |
| `[Inject] T` | any number | resolved from `ctx.Services` |
| `[MainArgument]` | at most one | the argument a `/tool:` call or a specifier rule targets |
| `[PathArgument(File = , Directory = )]` | on path arguments | tells the UI and the completions what the path is |

`[MainArgument]` and `[PathArgument]` are not decoration: they are how the argument stops being an anonymous string, for the model's schema and for the user's slash command alike.

## Behaviours

```csharp
DefaultExpectedBehaviour = ToolBehaviour.FileDelete,
PossibleBehaviour = ToolBehaviour.FileDelete | ToolBehaviour.AccessOutsideWorkdir |
	ToolBehaviour.AddonPackEdit | ToolBehaviour.PromptEdit | ToolBehaviour.ScriptEdit,
```

- `PossibleBehaviour` defaults to `DefaultExpectedBehaviour` when unset, so a tool that declares only the default keeps a usable card. Declare it when the default is narrower than what the tool can really do: the card offers one three-state toggle per flag in the envelope, writing `PolicyMask` (`AutoApprove` / `Disallowed`), and only while the approval level is policy-based.
- The gate reads `ctx.Call.ExpectedBehaviour ?? Descriptor.DefaultExpectedBehaviour`. The recomputer sets the first, the descriptor declares the second.
- Derive, do not rebuild:

```csharp
context.Call.ExpectedBehaviour = context.DeclaredBehaviour
	.With(!isAccessed ? ToolBehaviour.AccessOutsideWorkdir : ToolBehaviour.None)
	.With(AddonKindToolBehaviourConverter.Convert(addonKind));
```

A flag the code does not mention survives. A recomputer built from `ToolBehaviour.None` loses every flag it forgot, and nothing raises.

## Status, result and visual data

| Write | Channel | Audience |
|---|---|---|
| `ctx.Call.SetStatus(icon, title)`, `SetStatusTitle`, `SetStatusIcon` | InlineMarkup | user |
| `ctx.Call.SetProgress(value, min, max)` | progress bar | user |
| `ctx.Call.SetResult(text)`, `AppendResultLine`, `SetStructuredResult` | Markdown / JSON | model |
| `ctx.Call.AddAdditionalData(part)` | a chat control | user, chat only |
| `ctx.Call.AddAttachment(...)` | images, audio, video | model and user |

The card icon comes from the descriptor, so do not repeat it in every status: set the icon only when the state means something (`FileQuestion` for a missing file), and use `SetStatusTitle` otherwise.

Localized strings follow the existing shape: `tool.name.<tool>`, `tool.description.<tool>`, `tool.category.<category>` and `tool.status.<tool>.<key>` in `src/LLMDesktopAssistant/Localization/Resources/{iv,ru-RU}/tools.loc` (the file's namespace is `tool`, so the key there is `status.<tool>.<key>`). Read them with `Locale.GetKey(key) -> LocaleKeyBase` for the descriptor and `Locale.Get(key) -> string` / `Locale.Format(format, args...) -> string` for a status.

`CategoryIcon` sits next to `CategoryKey` and is set in the same initializer. It is a `VisualIconKind`: a Material name such as `FolderCog`, or a `path:` glyph (the shared icon reference is the `developers/icons` help page). A category is only a name, so the addon list takes the icon most of the addons of that category declare - a tool that sets `CategoryKey` and skips `CategoryIcon` contributes nothing to that choice.

## Status markup

The status renders through `InlineMarkup` (`src/LLMDesktopAssistant/Controls/Text/InlineMarkup.cs`), which is not Markdown. The whole grammar:

| Form | Renders | Notes |
|---|---|---|
| `*text*` | italic | |
| `**text**` | bold | |
| `**bold with *italic* inside**` | italic inside bold | a lone `*` inside `**` is safe |
| `` `text` `` | a `code`-class span | inline only, single backtick, the closing one optional |
| `<name:text>` | a colour when `name` is a colour, otherwise a span with the class `name` | see **Classes and colours** |

- Every interpolated value goes through `MarkupEscape()`, which prefixes `\` to `*`, `` ` ``, `<` and `>`. `MarkdownEscape()` was written for the other grammar and is not a substitute for it.
- There is no block syntax: no fenced code, no multi-line form, no lists, no headings. A fenced block pasted into a status renders as litter - that is why a script goes to `AdditionalData`.
- The parser is tolerant: an unterminated `<`, a forgotten `>`, or a name that is neither a colour nor a known class degrades to plain text and raises nothing. A typo turns a red "does not exist" into grey text, silently, so a migrated status is worth looking at once with your own eyes.

### Classes and colours

The classes are `Span.<name>` styles in `src/LLMDesktopAssistant/Styles/Custom/Text.axaml`: `code`, `success`, `warning`, `error`, `danger`, `info`, `primary`, `accent`, `secondary`, `tertiary`. Each one binds a theme resource (`StatusSuccessBase`, `StatusErrorBase`, ...), so a role reads the same in both theme variants. A role names the meaning, never the ramp: use `error`, not `red`, unless the colour itself is the point. A name outside both lists is not a class and renders unstyled.

A colour name is not a CSS name and not a theme key: it is resolved from Avalonia's `Colors` (the C# property names - `red`, `orange`, `mediumpurple`, ...), compared case-insensitively, with parsing as a literal colour as the fallback. So `#FF98D8` and `#80FF0000` both work, and in a hex value of four components **the first one is the alpha**: `#80FF0000` is half-transparent red.

## Steps

### 1. Find the module, or establish that it should exist

Grep for the tool name and for the module that should own it. Amending and creating are the same job past this step.

Anything that spawns a process, paints a terminal or opens a window belongs in `src/LLMDesktopAssistant.Desktop/ToolModules`; the core project stays portable.

*Done when:* the module is known, and so is the project it has to live in.

### 2. Read the descriptor and the capabilities together

The initializer and the methods are one contract. Read the name, the description, the behaviours, the icon, the localisation keys, and then the methods that produce the statuses and the result. Most faults are visible here: a status that no longer matches the description, a behaviour the code can produce but never declares, an icon nobody set.

*Done when:* every line of the initializer is backed by code, and every effect of the code is declared.

### 3. Decide the capability set before writing code

| Ask | Capability |
|---|---|
| Does anything about the call need to be shown while the arguments arrive? | `Streaming` |
| Does what the call will do depend on the arguments? Behaviours, a predicted state, a visual? | `Recomputer` |
| Can two invocations conflict, or is the path the same? | `SyncAnalyzer`, `StaticSyncKeys` |
| Does the tool decide its own Ask/Disallow, or need to see the rule? | `Approval`, `SpecifierAnalyzer` |
| Does the argument need to be a first-class thing for the model or `/tool:`? | `[MainArgument]`, `[PathArgument]` |

A tool with none of these is still a valid tool: it declares `DefaultExpectedBehaviour`, one icon and one `Main`.

*Done when:* every capability is either present or deliberately absent, and the reason is nameable.

### 4. Write it, keeping the three audiences apart

- the model's text: description, argument descriptions, result content - English hardcode
- the user's text: status, tool name, category - locale, plus the category icon (`CategoryIcon`)
- the gate's data: behaviours, decisions, sync keys - derived, never rebuilt from the empty set

*Done when:* the project builds and no status is written with `MarkdownEscape`.

### 5. Check the card facts

The addon card is built from the descriptor alone. An icon, a `PossibleBehaviour`, a category key with its `CategoryIcon` and a description key are what the user gets to see and toggle; a missing one is a blank card, not a runtime error.

*Done when:* the icon is set, `CategoryIcon` is set next to `CategoryKey`, the envelope covers every behaviour the code can produce, and the card's toggles would make sense to someone who has not read the module.

### 6. Report the diff against the model

Before calling a tool finished, read your own diff and walk the model above down it: the capability set, the behaviour derivation, the status ownership, the two text audiences, the icon. Migrations lose pieces here - a behaviour that moved but a flag that did not, a status left in Markdown, a preview left in place next to its recomputer.

*Done when:* every line of the diff has been named against the model, and anything left out is said out loud.

## Migrating an existing tool

The mechanical mapping from the pre-v2 API (`ReactiveToolResult`, the `result` parameter, `PreviewToolExecutionResult.InterruptingSuccess`) is historical: no such code remains in this repository. If one appears, treat it as a rewrite against **The model**, not as a rename - the shapes it produces are exactly the ones the model forbids.

The migration that is still live is the one from a working-but-bare tool to a first-class one:

1. `Preview` out: its behaviours become the recomputer's job, its error messages become `Main`'s, its `InitializedDecisions` becomes `ctx.InitializedDecisions`.
2. `DefaultExpectedBehaviour` down to what is true without looking at the arguments; the envelope goes to `PossibleBehaviour`.
3. `MarkdownEscape` to `MarkupEscape`, hardcoded English statuses to `tool.status.*`.
4. `SetStatus(icon, ...)` repeated everywhere to `SetStatusTitle`, with the icon carrying meaning only where the state changes.
5. A code block or a diagram out of the status, into `AdditionalData` behind `SharedContext`.

## Not built yet

The second reference tool is the shell executor, and it is the one that proves the parts `fs-delete_file` cannot:

- a script view with syntax highlighting in `AdditionalChatData`, created in streaming and updated in recompute, with the instance kept in `SharedContext`;
- behaviours parsed from the script (`PossiblyUnexpected` for unknown commands, `RunTerminal` for the terminal flavour);
- a `callDescription` argument that becomes the status, so the card reads "Building the project" instead of a command nobody can parse;
- a change of what the tool means, not only of how it is displayed.

Until that exists, the invariants it depends on are stated here but have never been exercised. Say so when a task depends on them.

## Traps

| Trap | What happens |
|---|---|
| `ToolInfo.Create` freezes the descriptor | mutating an addon afterwards throws; `Clone()` first |
| `[Inject]` resolves from `ctx.Services` | not from the chat's services; a chat-only service is absent in a task |
| a chat-only part in a task | silently dropped; only a native attachment survives |
| a recomputer that throws | the invocation fails before the confirmation it was describing |
| `ToolBehaviour.None` as the base of a derived set | every forgotten flag disappears from the gate |
| `MarkdownEscape` on an InlineMarkup status | backslashes and code spans leak into the card |
| `Preview` kept beside a `Recomputer` | two predictions, one of them stale, and the stale one can skip the policy |
| `InitializedDecisions` declared without `Approval` | `ToolInfo.Create` throws at load |
| a renamed tool | stale settings overrides and memorized consents |
