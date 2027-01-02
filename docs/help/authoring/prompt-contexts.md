---
order: 160
description: "Authoring scriptable prompt contexts: context/ file format, kind (live-tail or supersede), timeout, variability, json-input, params-schema, the body output contract in Lua, Python and shell languages, and common mistakes."
tags: [authoring prompt context, prompt context file, context/, live-tail, supersede, timeout, variability, json-input, asyncLua]
---
# Authoring prompt contexts

This page is the complete contract for a scriptable prompt context file. For what a prompt context is and how it behaves in the interface, see [Prompt contexts](../addons/prompt-contexts.md). Common fields such as `title`, `category`, `tags`, `icon`, `order`, `aliases`, `enabled` and `visibility` are described in [Common frontmatter fields](frontmatter.md).

## File and name

A scriptable context is a single file in `context/<name>.<ext>` inside an addon pack. The file name without the extension is the context name and must equal the `name` field in frontmatter. The name may contain Latin letters, digits, `-` and `_`, up to 64 characters. The name is also the XML tag that the model sees in its prompt, so keep it short and readable.

The extension chooses the language, the frontmatter comment style and where the script runs:

| Extension | Language | Frontmatter | Text channel | Runs where |
|---|---|---|---|---|
| `.lua`, `.alua` | Lua (AsyncLua) | `--[[` ... `]]` | `print(...)` | Every build |
| `.py` | Python | `"""` ... `"""` | stdout | Desktop build |
| `.sh` | Bash | lines with `#` before `---` (`#---`) | stdout | Desktop build, needs bash |
| `.ps1` | PowerShell | lines with `#` before `---` (`#---`) | stdout | Desktop build |
| `.bat`, `.cmd` | Batch | lines with `REM ` before `---` (`REM ---`) | stdout | Windows only |

Lua is the preferred language: it works in every build, runs on AsyncLua (so `await` is available), and has the chat's Lua API. A shell context spawns a process on every prompt build; a live-tail runs on every build of every turn, so prefer Lua unless the text is naturally the output of a shell command.

```lua
--[[
name: git-status
kind: live-tail
description: The current git branch and the changed files of the working directory.
timeout: 3000
--]]
local h, err = process.exec("git", { "status", "--short", "--branch" }, { cwd = "." })
if h then await h:wait(); print(h:stdout()) else print("git is unavailable") end
```

## Fields

| Field | What it means |
|---|---|
| `name` | The context name; must equal the file name without the extension. The name is also the wrapper tag. |
| `description` | Shown in the settings list and in addon search. A missing description produces a diagnostic. |
| `kind` | Where the text lands: `live-tail` or `supersede`. **Defaults to `supersede`** when omitted. Any other value is a fatal `InvalidKind` diagnostic and the context does not load. |
| `timeout` | Milliseconds the script may run. Default `2000`; a declared value is clamped to `1..10000`. Exceeding it kills the script and the context is absent. |
| `variability` | Optional display metadata shown as a card chip: `configdriven`, `rare`, `frequent`, `perrequest`. Defaults: `perrequest` for `live-tail`, `frequent` for `supersede`. It drives no behaviour. |
| `json-input` | How `previous` arrives: `auto` (default) gives the text itself; `true` gives its JSON form (`""` quotes included) for a body that decodes it. An absent `previous` is nil/None/absent in both modes. `false` is refused for Bash and Batch. |
| `params-schema` | Declares user settings shown in the card's **Parameters** block. The body reads them through `params`. See [Common frontmatter fields](frontmatter.md). |

`order`, `aliases`, `enabled`, `hidden` and other common fields are accepted as for every addon kind.

## Choosing the kind

The only design decision is `kind`:

- **`live-tail`** - the text is injected into the current request only, recomputed on every prompt build, never persisted. Use it for facts that are cheap to recompute and worthless once stale: time, branch, dirty files, environment probes. "If it matters, it will be re-read."
- **`supersede`** - the text is persisted as a stamp on the agent's message and re-injected when the older stamp goes stale. Use it for information the model must keep seeing across a long turn or after a compaction: project rules, a list it has to keep in mind.

**`kind` defaults to `supersede`.** Omitting it on a "current state" context silently turns it into a persisted stamp that re-announces itself whenever the text changes. Write `kind` out explicitly.

## What the body receives and returns

The only output that becomes the context is the collected text. Empty or whitespace-only output means "no context this time": no tail and no stamp. A runtime error, a non-zero exit code or a timeout also means "no context", plus a warning in the log.

**Lua (AsyncLua)** - in-process, `await` works:

- `previous` - the previously injected text (already wrapped, tags included) or `nil`;
- `print(...)` - each call adds a line to the context text;
- the chat's whole Lua API is available (`fs`, `process`, `json`, `regex`, ...); `print(print_namespace_manuals("fs"))` documents it in-app.

**Python** - a child process from a temporary `.py` written into the reserved script folder (`%LOCALAPPDATA%\.llmassist\temp\scripts`) and deleted afterwards:

- `previous` - a module-level global, `None` when there is nothing yet;
- **stdout is the only channel**; stderr is not read and does not become the context;
- a non-zero exit code means "no context", plus a warning in the log;
- needs a Python runtime and the Desktop build.

**Bash, PowerShell, Batch** - a child process from the same reserved folder:

- `previous` - a global variable (`$previous` in bash, `$previous` in PowerShell, `%previous%` in batch), absent when there is nothing yet; JSON text when `json-input: true`;
- **stdout is the only channel**; stderr is not read;
- a non-zero exit code means "no context", plus a warning in the log;
- encoding: UTF-8 for `.sh`, UTF-8 with a BOM for `.ps1`, ASCII preamble for `.bat`; Batch is Windows only.

`params` is available in every language when `params-schema` is declared. A context cannot mutate the chat, cannot render UI and is not callable: a context that needs to *do* something is a tool or a slash command, not a context.

## What the model sees

The collected text is wrapped into an XML tag named after the context. A name that starts with a digit gets an underscore prefix:

```xml
<git-status>
## main...origin/main
 M README.md
</git-status>
```

- `live-tail` text goes into the `<system-reminder>` of the current request, next to the pending assistant message.
- `supersede` text is stored as a stamp on the agent's message and re-injected when the older stamp goes stale. A new stamp appears only when the rendered text differs **byte-exactly** - so trim trailing newlines: `print(x)` and `print(x, end="")` produce different tags.

## Where the file goes

A `context/` folder inside an addon source: `.agents/` or `.llmassist/` in a repository for project contexts, `.llmassist/packs/<pack>/` for a pack, `%LOCALAPPDATA%\.llmassist\` for machine-wide contexts. One file per context; the extension picks the language.

## Checking and common mistakes

After editing the file, save it. The change is picked up without a restart (or at the end of the assistant's current step if the assistant wrote the file; `dass.addon.reload()` picks it up immediately inside the same run). Check the card in **Chat settings → Addons → Prompt contexts** for diagnostics and the kind/variability chips, then send a message and look at the prompt preview or the context in the request. An agent can check the catalogue with `addon-search` and `addon-info` (read-only: it cannot run a context); called with the addon name, `addon-info` also diagnoses the addon: it says explicitly when the context is absent from the addon set (a disabled pack or a file outside the scanned folders), when it has a fatal diagnostic, and when it is disabled for the agent - and it shows the addon's diagnostics, fatal or not.

Common problems:

- **`kind` omitted on a live-tail intent.** The default is `supersede`; the context silently becomes a persisted stamp. Write `kind: live-tail`.
- **Frontmatter delimiters copied between languages.** They do not agree: `--[[ ]]`, `"""`, `#---`, `REM ---`.
- **A `#` inside a value of a `#`-prefixed frontmatter** (`.sh`, `.ps1`). YAML reads it as a comment and cuts the string; quote the value or reword it.
- **`name` does not match the file name.** The card shows a diagnostic and the addon is hard to find.
- **A trailing newline from `print`.** Harmless for `live-tail` (a blank line inside the tag), but for `supersede` it is a guaranteed "change" the first time the script switches between `print` styles.
- **A slow body.** A live-tail runs on every build; an expensive probe quietly taxes every message.
- **Expecting the context to act on the chat.** A context cannot mutate the chat, cannot render UI and cannot be invoked; it only produces text for the prompt.
- **Expecting addon search to run the context.** Agents see prompt contexts only as a read-only catalogue entry (name, kind, variability, timeout); they can describe a section but cannot inject, refresh, reorder or tear one down.

## See also

- [Prompt contexts](../addons/prompt-contexts.md) - what a prompt context is and how to use and configure it.
- [Common frontmatter fields](frontmatter.md) - fields shared by all addons, including `params-schema`.
- [Authoring templates](templates.md) - prompt parts are the static side of the prompt, contexts are the dynamic one.
- [Authoring addons](../authoring.md) - where addon files go and how to check them.
