# dASS - Desktop Assistant

dASS is a cross-platform C#/Avalonia application for LLM and agentic interactions. This repository is
its source: your edits need a rebuild and never affect the running instance.

Two agentic systems coexist: **chat agents** (live in a chat, triggered by user messages, ordered by
*execution stages*, never parallel) and **agentic tasks** (run once: chat naming, memory recording,
`agent-call`, predefined *sub-agents*).

## Build & verify

Do not read source files to learn signatures - write the call, build, and fix the errors. Even when you
have to invent a signature first, that is cheaper than observing.

```powershell
dotnet build "src/LLMDesktopAssistant/LLMDesktopAssistant.csproj"
$a = Join-Path $env:TEMP "dass-temp-build"   # $env:TEMP does NOT expand inside single quotes
dotnet build "src/LLMDesktopAssistant.Desktop/LLMDesktopAssistant.Desktop.csproj" -p:UseArtifactsOutput=true -p:ArtifactsPath="$a"
```

Build each project separately, never the whole solution, and **never pipe the build output**
(`| Select-Object -Last 40`): it breaks the console encoding (Cyrillic becomes mojibake) and kills the
live streaming of the shell tool.

**The Desktop project is the running application.** Its `bin`/`obj` files are locked by the instance you are
talking to, so nothing - not a build, not `dotnet test` - may write there; the artifacts flags are not a
convenience, they are the only way it works at all. The same flags apply to its test project:

```powershell
$a = Join-Path $env:TEMP "dass-temp-build"
dotnet test "tests/LLMDesktopAssistant.Desktop.Tests/LLMDesktopAssistant.Desktop.Tests.csproj" -p:UseArtifactsOutput=true -p:ArtifactsPath="$a"
```

Core tests (`tests/LLMDesktopAssistant.Tests`) touch no locked file and run plainly.

**Never lower the verbosity of a `dotnet build` or `dotnet test`** (`-v q`, `-v m`, `-v minimal`, `--no-restore`
on a test run that still has to build): the summary line - how many tests ran, how many failed - is the whole
point of running them, and quiet output makes a green run indistinguishable from a run that found nothing. The
default verbosity is the correct one; the only reason to touch the flags is the artifacts path above.

## Code style

Tabs for indentation, Allman braces, block-scoped `namespace X { }`. `net10.0` with `Nullable` and
`ImplicitUsings` enabled, `LangVersion=latest`; `LLMDesktopAssistant.Controls.Icons` is a global using.

- Injected dependencies -> primary constructor parameters, used by name, **no backing field**:
  `public class Foo(IBar bar) : IFoo`. Real state -> `private readonly _camelCase = ...`.
  Private `const` -> `camelCase`, no prefix.
- Properties go through the `field` keyword: `set => SetProperty(ref field, value);`. Never hand-write
  backing fields and never use `[ObservableProperty]`.
- Collection expressions `[]` everywhere. `var` when the type is obvious from the right side, an
  explicit type when it is not or when it documents intent.
- `Async` suffix and a trailing `CancellationToken cancellationToken = default` on every
  `Task`-returning method.
- `I`-prefixed interfaces. `#region` only to group one interface's members
  (`#region IList (read-only adapter)`), never to split a class into halves. No `this.`.
- Comments are English one-liners that explain *why*, not *what*.
- Domain suffixes are load-bearing, do not invent synonyms: `*Info` addon model, `*Descriptor` agent
  configuration, `*Instance` GUID reference, `*Service`/`*Provider`/`*Processor` DI behaviour,
  `*Settings` a category carrying `[SettingsRoute]`.
- No user-facing string literals - `Locale` keys and `.loc` resources (see **Localization**). No manual
  `services.AddScoped` in feature code - use the attributes (see **Dependency injection**).
- Do NOT use long dash (—) in both XML-docs, Lua manuals and comments, use short dash (-) instead.

XML docs: every public member gets one, and so does a private member when it needs an explanation or
when the algorithm is non-obvious. `<summary>` is **always multi-line** - never
`<summary>One line.</summary>`, and never hide a real explanation behind a bare `<inheritdoc/>`:

```csharp
/// <summary>
/// The name used to identify the addon for deduplication and agent selection purposes.
/// </summary>
public string Name { get; set; }
```

Brevity is part of the standard. A `<summary>` is one sentence that says what the thing *is*; `<remarks>`
is for the trap, the why, or the invariant a reader would otherwise break - not for restating the body,
walking through every branch or repeating the parameter names. Three paragraphs usually mean the member
does three things.

## Where things live

| Need | Entry point |
|---|---|
| Chat turn pipeline | `LLM/Services/ChatExecutionService.cs` |
| Prompt for one agent | `LLM/Services/Prompting/AgentPromptComposer.cs` -> `AgentEffectiveMessagesProvider` -> `PromptAnchoredSectionProcessor` |
| One SCM section | `Prompting/Context/Providers/<Name>/` (state provider, state renderer, delta provider, delta renderer) |
| Message visibility / quoting | `LLM/Services/Prompting/MessageVisibilityService.cs`, `ChatMessageQuoteRenderer.cs` |
| Toolset for an agent | `LLM/Services/Tools/ToolsetBuildingService.cs` |
| Slash command | `SlashCommands/SlashCommandResolver.cs`, input side in `SlashCommands/Input/` |
| Addon loading | `Addons/Loading/`, per-kind folders in their own domain (`Agents/SubAgents/`, `Prompting/Skills/`, `SlashCommands/`) |
| Chat agent | `Agents/ChatAgentDescriptor.cs` (configuration) vs `Agents/ChatAgentInstance.cs` (a GUID reference held by execution stages) |

### Projects

- `LLMDesktopAssistant` - core Avalonia project, contains platform-independent code and features.
- `LLMDesktopAssistant.Android` - Android project, provides no platform-specific features at this time, but most features are still available.
- `LLMDesktopAssistant.Blazor` - Blazor Server WebUI (no WASM is used), hosted from **`Desktop`**, but references only core (so `Desktop` project can reference `Blazor` and inject services needed to launch it). WebUI can be launched only from the **chat** scope, so a chat is required to launch.
- `LLMDesktopAssistant.Desktop` - cross-platform desktop project that can launch WebUI and run external processes.

### Desktop project

Anything that touches an OS process or a real window lives in `src/LLMDesktopAssistant.Desktop`, not
in the core project: `Execution/` (`ProcessLauncher`, `TerminalRun`, `Terminals/TerminalView`),
`Scripting/ExternalProcess/` (the out-of-process script engines - Python, Bash, Batch and PowerShell, plus the
tool, slash-command and prompt-context flavours), `Scripting/{Python,Bash,Batch,PowerShell}/` (the interpreter
locators and their settings blocks), `Scripting/Lua/API/LuaApiProcess.cs`,
`ToolModules/` (`shell-execute`, `python-execute`, `DesktopFilesystemToolModule`), `Services/`
(explorer and link openers), `Markdown/MermaidPreviewProvider`.

A feature that shells out, spawns an interpreter or paints a terminal belongs there - the core project
must stay portable (the `.Android` build references it).

## Localization

`.loc` files are embedded resources under `src/LLMDesktopAssistant/Localization/Resources/<locale>/`
and are auto-imported by `LocFileLocalizationManager` - drop the file in, nothing to register.

```
// Comments are single-line and must start with '//'
%locale:
%namespace: model

// full key is 'model.capability.chat'
capability.chat: Chat completions
```

`%locale:` empty means the invariant `iv` locale; `%namespace:` prefixes every key in the file.

**Trap**: in `fs-grep`, search for the *key body* (`capability.chat`), never for the full
`model.capability.chat` - the namespace is declared separately, so the full key matches nothing. The
file name is not the namespace either (`tools.loc` holds the `tool` namespace).

```csharp
LocaleKeyBase dynamicKey = Locale.GetKey("tool.name.fs-edit");   // localized lazily
LocaleKeyBase constKey = Locale.GetConstKey("Edit file");        // static text, no lookup
string text = Locale.Get("tool.name.fs-edit");
string? missing = Locale.TryGet("tool.name.fs-edit");            // null instead of the key
string formatted = Locale.Format("tool.name.fs-edit", count);    // string.Format over the localized template
```

```xml
<Button Content="{loc:Loc common.save}"/>          <!-- static key -->
<TextBlock Text="{loc:Loc {Binding TitleKey}}"/>   <!-- reactive LocaleKeyBase -->
```

## Settings

`SettingsManager` works with `SettingsCategory<TObject>` where `TObject : SettingsObject`. A category
carries `[SettingsAttribute("file-name")]` for its JSON file, is serialized with `System.Text.Json`
(string enums, own derived-type resolution through `[JsonDerivedAttribute(typeof(Base), "discriminator")]`)
and auto-saves on even deep changes via `ChangeTracker` - mark properties it must not walk with
`[ChangeTracker.Untracked]` (complex objects, `Task`).

- App settings: inject `ApplicationSettingsAccessor` and use its `ApplicationSettings`. **Always** the
  accessor, never a fresh instance - it is the seam tests replace.
- Chat settings: inject `IChatSettingsService`, use its `.Settings`.

### Inheritance

`Chat` settings inherit from `Application`, `Agent` settings from both levels. Every category needs
`[SettingsRoute(nameof(Route))]`, every inheritable property needs `[InheritedChatSetting]` (Chat) or
`[InheritedChatAgentSetting]` (Agent). The generator then adds `<Prop>Inheritance`
(`ChatSettingsInheritanceLevel`: `Application` | `Profile` | `Agent`), `GetEffective<Prop>(chatSettings)`
and `SetEffective<Prop>(chatSettings, value)` - the Chat-side getters take no argument.

```csharp
var readPerms = agent.Read.GetEffectiveReadPermissions(chatSettings.Settings);
var skillSources = chatSettings.Skills.GetEffectiveSources();
```

Read the *effective* value, and set through the inheritance level: assigning the raw property while
the level is still `Application` is silently ignored by the getter.

## Addons

Skills, sub-agents, tools, memory blocks, prompt contexts, slash commands, hooks, templates, Lua scripts
and help pages are all *addons*, discovered from *addon packs* on disk. Infra is in
`src/LLMDesktopAssistant/Addons/`; each kind's model, parser and locator live in that kind's domain
folder. A pack is a directory scanned for one folder per kind:

| Kind | Folder | Layout |
|---|---|---|
| `Skill` | `skills/` | `skills/<name>/SKILL.md` or `skills/<name>.md` (`.md`, `.mdx`) |
| `SubAgent` | `agents/` | `agents/<name>/AGENT.md` or `agents/<name>.md` |
| `Tool` | `tools/` | extensions of the registered script engines - see *Scriptable languages* below |
| `MemoryBlock` | `memory/` | `memory/<name>/BLOCK.md`, plus optional `data/**/*` |
| `LuaScript` | `scripts/lua/` | `.lua`, `.alua` |
| `Template` | `templates/` | LLT template extensions |
| `PromptContext` | `context/` | `context/<name>.<ext>` - one script per context |
| `SlashCommand` | `commands/` | `commands/<name>.<ext>` - a single file, no folder form |
| `Hook` | `hooks/` | `hooks/<name>.<ext>` - one script per tool-pipeline event, no folder form |
| `Help` | `help/` | any `.md` at any depth under `help/` - the folder tree is the page tree, `assets/` skipped |

Packs are discovered under the working directories, the user profile and `Directories.AddonPacks`, plus
other runtimes' home folders (`.agents`, `.claude`, `.gemini`, `.codex`, `.github`, `.cursor`, ...) -
**expect addons you did not create**.

Adding a kind = `<X>Info : AddonBase<X>` + parser + `IAddonFileLocator<X>` (`Folders`, `Extensions`,
`AllowShortFormat`, `FullFormatName`) + `IAddonTypeDescriptor` marked `[AddonTypeDescriptor]` +
`AddonSetCollectorBase<X, TChange>`, plus an optional card factory and search provider.

### Hot reload

Addon managers are invalidated after every write to an addon file and after every script tool call
(`shell-*`, `python-execute`, `lua-execute`, a Lua tool). That covers every kind of addon: a
skill, sub-agent, tool, memory block, slash command, hook, prompt context, template or help page is
recollected, announced to the agent in the next prompt and usable before the next agent step, so
`/addon-reload` is redundant and can be used as the last escape hatch.

A Lua script is the one kind with live state behind the file, and that state is **re-run**, not merely
re-read. The old chunk is told first: a script returns `before_update, before_disable` (or one function,
called with `is_before_disable`). `before_update` runs when the same file is being replaced and its new
version takes over - the old chunk is still compiled and still in the config, so only what the new
version will not recreate needs releasing. `before_disable` runs when no version will remain: the file
removed, the script disabled, a dependency lost, or the new chunk failing to compile. Nothing is
unregistered automatically - chat data handles included stay attached until the chat closes unless the
handler takes them down. An edit therefore keeps an appended window in place; a syntax error does not,
because `before_disable` removed the old window and the next successful load appends a new one at the
default geometry.

The one exception is an addon written from inside a script and then used in the same run: the managers
are invalidated when the tool batch ends, so the file just written is invisible until then.
`dass.addon.reload()` inside the script, called once after the last write, recollects it immediately.

### Scriptable languages

A scriptable tool, slash command or prompt context is one file whose extension picks the engine:

| Language | Extensions | Frontmatter | Runs where |
|---|---|---|---|
| Lua | `.lua`, `.alua` | `--[[` ... `]]` | every build, in-process |
| Python | `.py` | `"""` ... `"""` | Desktop, separate process |
| Bash | `.sh` | `#---` ... `#---` | Desktop, needs bash (Git Bash on Windows) |
| PowerShell | `.ps1` | `#---` ... `#---` | Desktop, `pwsh` 7 or Windows PowerShell 5.1 |
| Batch | `.bat`, `.cmd` | `REM ---` ... `REM ---` | Desktop, Windows only (the descriptor claims the extensions there only) |

The out-of-process four share `ExternalProcessScriptEngineBase`: a language adds a script builder, a document
encoding and an interpreter locator, and nothing in the parsers or the kind adapters. Facts that cost a session
to relearn: a `#` inside a value of a `#`-prefixed frontmatter starts a YAML comment unless the value is quoted;
`argument-schema` must be a YAML **string** (a `|` block) - a flow mapping is dropped silently; `json-output` and
`run-terminal` are impossible for Lua (in-process, no stdout channel); and a builder may refuse a document, which
lands as a `ProcessFailed` result because `BuildScript` runs inside the guarded `try`.

### Lua runtime (AsyncLua)

One `LuaState` per chat is **not** a serialization point. The state is thin: a call's execution state lives on
its own C# stack, the interpreter builds the frames per call, and the tables are thread-safe (methods are serialized
per-table) - so any number of bodies may run concurrently, and neither `LuaService` nor `LuaStateManager` holds
an execution gate. A `LuaCallingContext` is cloned per call (`WithCancellation`, `WithAmbient`), so the ambient object and
the cancellation token are per call too.

Do not add a gate "because the chat has one state". The serializations that do exist are elsewhere and for
other reasons: `LuaScriptTree._lock` keeps two reconcile passes apart, `JsonRpcFrameWriter` keeps frames from
interleaving on the wire, and a `sequential` hook chain is ordered by `HookInfo.Order` because each hook
replaces `previous` and a blocker stops it. In a Lua `rpc.listen`, concurrency is the connection's own
`parallel_in`, nothing listener-wide.

## Slash commands

A slash command is a **user-only** token at the very start of a message (`/skill:grilling`,
`/agent:web-searcher <input>`, `/tool:fs-read path=README.md`) that runs a runtime action before the
message reaches the model. An agent cannot run one and does not need to: skills, sub-agents and tools
are reachable directly. What it *can* do is read the catalogue served to `addon-search` /
`addon-list_available` / `addon-info`, so it quotes the exact token instead of inventing one.

Three sources, mirrored by `SlashCommandOrderTiers`: **native** `2000` (built in code) > **scriptable**
`1000` (files in `commands/`) > **derived** `0` (one per skill, sub-agent and tool).

1. `SlashCommandExtractor` is the **single owner of the `/` marker**; everything downstream is
   slash-free (`//` escapes a literal leading slash).
2. `SlashCommandResolver` + `SlashCommandMatcher` - exact match, total order is exact name > alias,
   then `OverrideOrder` desc, `Order` asc, `Key`.
3. Arguments: the schema lives on the **executor** (`ISlashCommandExecutor.ArgumentSchema`);
   `SlashCommandArgumentParser` + `SlashCommandArgumentBinder` apply defaults and validate. An invalid
   set blocks the send.
4. Execute under a `ChatExecutionLevel.Command` token - the executor **mutates `ctx.Message` directly**.
   `SlashCommandIntent.Resolve(generateIntent, command.Generate, result.Generate)` can only *lower* the
   caller's intent.
5. `SlashCommandFingerprint` goes into `AdditionalData`; `MessageContentProjector` shapes the model-facing
   content by `ModelFacingMode` - `Raw` (default) sends the content as typed, `Neutral` replaces it with
   the bare `/<token>`, `Hidden` drops it - plus whatever `AdditionalMessageContentPart`s the executor added.

The three derived providers read `GetAvailableAddons()`, deliberately **not** the agent's toolset: for
`/tool:<name>` that is the chat's whole tool surface, so a tool can be runnable by hand while no agent
may call it. `ToolCommandExecutor` builds the `ToolCall` the model would have emitted, attaches it to the
command's own user message and runs it with `ToolInvocationSource.Command` - no policy, no confirmation -
then returns `generate: false`. Its arguments are keyed-only (`/tool:fs-read path=README.md`), mapped from
the tool's JSON Schema by `ToolArgumentSchemaMapper` (unknown types degrade to an unvalidated string).
`SkillCommandExecutor` injects the skill body in full, expanded through `SlashCommandVariableExpander`
(`$ARGUMENTS`, `$SKILL_NAME`, `$SKILL_DIR`); `SubAgentCommandExecutor` runs like `agent-callsub` with a
`wait` argument (default `true`).

Settings: `ChatCommandSettings.EnableCommands` is a chat-local master gate (never inherited),
`CommandsSet` holds per-command overrides keyed by `SlashCommandInfo.Key`.

## Prompting & SCM

The per-agent pipeline is `AgentPromptComposer` (messages + tools bundle, header mode, toolset-cache
invalidation) -> `AgentEffectiveMessagesProvider` (effective messages plus active `ContextCheckpoint`s)
-> `PromptAnchoredSectionProcessor` (SCM stage) -> message conversion and hooks.

SCM keeps the prompt prefix **byte-stable** and reports state changes as **events in the message
stream** instead of silently rewriting the prompt. Mode is per-agent: `ChatAgentDescriptor.Context.PromptMode`.

| Mode | System prompt source | Change tracking |
|---|---|---|
| `Dynamic` | rebuilt on every request | none |
| `Static` | frozen in agent config until manual refresh | none |
| `Hybrid` | bytes blitted from a `PromptStateAnchorMessageData` in history | anchors + deltas + rebaseline |

**Traps in `Hybrid`**: history is append-only, so dead anchors stay inert and are never deleted; a
`ContextCheckpoint` cut newer than the anchor forces a rebaseline; everything is per-agent (`AgentId`);
`MaxVisibleRounds` is deliberately ignored, since a round window would evict the anchor.

A *section* is one tracked unit of prompt state, implemented as a state provider + state renderer +
delta provider + delta renderer quartet under `Prompting/Context/Providers/<Name>/`. Addon-backed
sections share `AddonSectionDeltaEngine`: a new item is announced in full, an unchanged one by name, a
changed one field-by-field, and hiding an item is silent.

`ContextCheckpoint` carries the `[Flags] ContextCheckpointKind` (`Shield`, `Summary`, `ToolCompaction`,
`ForcedToolCompaction`, `ReasoningCompaction`). `AgentContextSettings` carries `PromptMode`,
`MaxVisibleRounds`, `DisabledFlags`, `Snapshot` and `ContextSet`.

### Scriptable prompt contexts

A prompt context addon can be a **script**: `context/<name>.lua|.alua|.py` with YAML frontmatter
(`--[[ ]]` / `"""` - the engine's descriptor owns the markers). Native sections are `anchored`; a script
is `kind:` `live-tail` (default) or `supersede`:

| Kind | Receives | Text lands |
|---|---|---|
| `live-tail` | - | this request only (`<system-reminder>` next to the pending assistant) |
| `supersede` | `previous` = previously injected text | a persisted stamp, re-injected when the old one goes stale |

The contract is one line: stdout is the context text, empty/whitespace means "no context", and the
engine never compares - the provider does, byte-exact. Text is wrapped as `<name>\n...\n</name>` (a
digit-leading name gets an `_` prefix). `timeout:` defaults to 2000 ms with a 10 s ceiling; a timeout or
an error is a log warning and an absent section, never a broken request. A **Lua** body runs in the
chat's own state, and the scripting environment is identical everywhere: what differs is the ambient
`LuaExecutionContext` (`Tool`, `ToolResult`, `Command`, `Message`, `Agent`) that the APIs read the
"current" thing from, so a prompt-context script can act on the chat exactly like a tool can.
Out-of-process scripts (`py`, `sh`, `ps1`, `bat`) have stdout only; one that needs the chat has to
open an `rpc` server of its own.
Discriminators are `script:<name>`, so a script can never
shadow a native section. The parsed addon is cached app-wide, so providers must resolve chat services
from `EffectiveChatContext.Services` instead of capturing them.

## Dependency injection

Microsoft.Extensions.DependencyInjection plus a reflection-based registration of our own, in three scopes:

| Scope | Attribute | Lifetime |
|---|---|---|
| App | `[Service]` (`ServiceAttribute(Type? serviceType = null)`, repeatable) | singleton |
| Chat | `[ChatService]` (`ChatServiceAttribute`, repeatable) | scoped, one scope = one chat |
| WebUI | `[WebUIService(IsScoped = true)]` (not repeatable) | ASP.NET web app |

All App services are visible in Chat, all Chat (and App) services in WebUI. Sugar: `[ToolModule]` for
`ToolModule` inheritors and `[LuaApi]` for `LuaApiBase` inheritors, both `chatScoped = true` by default.

```csharp
[Service(typeof(IAgentTaskExecutor))]
public class AgentTaskExecutor(/* injected deps */) : IAgentTaskExecutor
{
	...
}
```

A `ServiceConfigurator` subclass with `[ServiceConfigurator(ServiceScope.App)]` or
`[ServiceConfigurator(ServiceScope.Chat)]` registers a family of types at once (that is how tool modules
are split into chat-scoped and singleton); remember that **chat services are scoped**, so `AddScoped`
there, not `AddSingleton`.

## MVVM

`ViewModelBase` for view models (`NotifyPropertyChanged` for parts/items inside one), reflection-based
view location via `[ViewModelFor(typeof(SomeView))]`.

```csharp
[ViewModelFor(typeof(SomeView))]
public class SomeViewModel : ViewModelBase
{
	private bool _enabled;
	public bool Enabled
	{
		get => _enabled;
		set
		{
			if (SetProperty(ref _enabled, value))
				RaisePropertyChanged(nameof(EnabledChanged));
		}
	}

	private RangeObservableCollection<int> _ids = [];
	public RangeObservableCollection<int> Ids
	{
		get => _ids;
		set => _ids.Reset(value);   // Reset the collection, don't replace the property
	}
}
```

Dialogs go through `DialogManager.ShowDialogAsync(vm)` / `DialogManager.CloseDialog(result)` with
`ConfirmDialogViewModel` (`Title`, `Description`, `ConfirmText`, `CancelText`, `IsDanger`) and localized
strings from `Locale.Get`.

## Utilities (`LLMDesktopAssistant.Utils`)

- `RangeObservableCollection` - thread-safe `ObservableCollection` that always reports `OldItems` **and**
  `NewItems`. Use `Reset(IEnumerable<T>)` in setters to reset the collection, not the property.
- `ReadOnlyObservableCollection` - wrapper over any `IReadOnlyList<T>` / `INotifyCollectionChanged` /
  `INotifyPropertyChanged`.
- `AsyncCache` - thread-safe async dictionary with cleanup intervals and sliding expiration.
- `ChangeTracker` - deep tracker for one reactive object; `[ChangeTracker.Untracked]` opts properties out.
- `Disposable` - base for disposable objects or a direct `new Disposable(() => ...)`.

## Handoffs

Handoff documents live in `.llmassist/handoffs/`, one file per completed phase, named
`<YYYY-MM-DD>-<effort-slug>-<phase>.md` (e.g. `.llmassist/handoffs/2026-10-17-tool-execution-v2-p3.md`).
The `/handoff` skill writes there - not to the OS temp directory. Older one-off handoffs may sit
directly under `.llmassist/`; find the latest with `fs-glob '.llmassist/handoffs/*.md'`.

When continuing a multi-session effort, read the latest handoff first: it points to the spec, plan,
tickets and commits instead of repeating them.

## Help documentation (`docs/help/`)

`docs/help/` is the built-in help: the same markdown pages the Help viewer shows and that agents read
through `addon-search` and `addon-info`. Every page is written for **both** audiences at once.

Two areas, two jobs:

- `docs/help/addons/*` - the **user guide**: what a thing is, why to use it, how it looks and behaves in
  the UI, how to configure it, how to fix it. Written for a user who has never seen the dASS source and
  does not know any internal names.
- `docs/help/authoring/*` - the **author reference**: the complete file format, frontmatter fields,
  schemas, body contracts and pitfalls, so an agent can create or fix an addon file without reading
  the C# source or `.agents/skills/`. The common frontmatter fields live once in
  `authoring/frontmatter.md`; do not repeat them on every kind page.

An agent must be able to answer "where is this setting, what does this button do" by reading the user
page, and answer "what fields does this file need, what does the body return" by reading the authoring
page. A page that only makes sense with the source open is not finished.

### Isolation: what may appear where

User pages (`addons/`) speak only about what the user sees and does:

- UI section paths and labels exactly as they appear in localization (for the page's language);
- file locations, file extensions, the public frontmatter fields, folders, commands the user types;
- user-visible behaviour, defaults, inheritance, reload behaviour, diagnostics and fixes.

Never put in a user page: C# class or interface names (`AddonSetCollectorBase`, `LuaService`), code
properties and ordering fields (`OverrideOrder`, `Order`, `IsFixed`, `Change`, `Key`), manager or cache
invalidation, DI scope names, database/storage details, log line internals, function signatures, or any
other implementation detail. If a sentence names something the user cannot see in the UI or in an addon
file, it belongs in `authoring/`, not in `addons/`.

Authoring pages may name the addon file contract - frontmatter keys, glob patterns, event names, API
functions, version restrictions, diagnostics - but still not the dASS C# structure behind it. "What the
body receives and returns" belongs there; "how the host implements it" does not.

Every factual claim is checked against code and localization before it is written. Examples: the Lua
engine is **AsyncLua** (`await` works), the process API is `process.exec` (returns a handle immediately;
`await handle:wait()`), versioning is `metadata.version` with dependency restrictions, `/addon-reload` is
an emergency command (ordinary edits are picked up automatically), `/lua-reset` touches Lua only. Do not
repeat a skill or an old doc blindly - skills can lag behind the code.

### Readability

- **Context first.** Start a page with what the thing is and when a user would want it. Never open with
  a bare internal sentence or a compressed summary that assumes the reader knows the pipeline
  ("a tool batch ends", "managers are invalidated").
- **Explain a term at first use.** Frontmatter, addon pack, scriptable addon, sub-agent, live-tail,
  supersede, namespace, hook verdict - one short clause in the page's own words.
- **Full sentences and scenarios.** Say what happens to the user and how to see it. Examples beat
  abstractions; one concrete command or file goes with every non-obvious rule.
- **The same page serves an agent.** Each page has a short "If you are an agent" section where the agent
  would act differently from the user (what to read, what to create, that it cannot run a context or a
  command). Do not write separate agent pages.
- **Keep the skeleton.** User page: what it is / where files live / how it behaves / configuring in the
  UI / troubleshooting / If you are an agent / See also. Authoring page: file and name / fields table /
  body contract / lifecycle and limits / checking and common mistakes / See also. Omit empty sections,
  keep the order.
- Cross-link in both directions: `addons/<kind>` links to `authoring/<kind>`, and the authoring page
  links back; `authoring.md` and `addons.md` list every kind.

### Files, language and metadata

- Every page exists twice: neutral `name.md` (English) and `name.ru-RU.md` (Russian). Both carry the
  same structure, links and facts; a page is ready only when both exist.
- Frontmatter is mandatory: `order`, `description`, `tags`. Neutral tags are English only; `.ru-RU.md`
  tags include the Russian words the user/agent will search for plus file identifiers (`SKILL.md`,
  `tools/`). Never put Cyrillic tags in the neutral file.
- `description` is a complete sentence describing the page for the addon catalogue; the first prose
  line is still an introduction, not a substitute for `description`.
- Short dash `-`, not the long dash, in every help file. UI paths use the arrow `→`.
- Links are relative markdown links. Check that every target exists; links are resolved against the
  page folder and stay inside the same help tree scope.

### Mandatory checklist before finishing help work

- [ ] Every touched kind has both `addons/<kind>.md` and `addons/<kind>.ru-RU.md`; every authoring
      change has both `authoring/<kind>.md` and `.ru-RU.md`.
- [ ] Frontmatter present with `order`, `description`, `tags`; neutral tags contain no Cyrillic, RU tags
      contain Russian search words.
- [ ] Every UI path, button, checkbox and option name matches the localization in that language.
- [ ] Every API, frontmatter field, command and restriction exists and behaves as written (checked in
      code/loc); examples use the real async style (`process.exec` + `await h:wait()`, AsyncLua `await`).
- [ ] User pages contain no C# names, internal fields (`OverrideOrder`, `IsFixed`, ...), manager
      invalidation, DI, storage or source structure.
- [ ] Contract tables live in `authoring/` only; user pages keep only a minimal example and a link to the
      authoring page; common fields are not duplicated across kind pages.
- [ ] Each page opens with context, explains terms at first use, and has the "If you are an agent"
      section where relevant.
- [ ] Relative links resolve in both languages; back-links between `addons/` and `authoring/` exist.
- [ ] No long dash; RU and EN pages say the same thing.

## Docs map

- `GLOSSARY.md` at the repo root - domain vocabulary; ADRs in `docs/adr/`.
- `docs/issues/` - the local markdown issue tracker (`docs/issues/README.md`); canonical `Status:`
  values are `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`.
- `docs/ideas/` - idea-and-proposal tickets per scope; `docs/help/` - user-facing help, embedded as resources.
- `docs/agent-reports/` - filed reports about dASS misbehaving (the `/dass-report` skill).
