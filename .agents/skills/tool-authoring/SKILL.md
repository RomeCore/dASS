---
name: tool-authoring
description: Write or amend a dASS scriptable tool - the .lua / .alua / .py / .sh / .ps1 / .bat / .cmd file in a tools/ addon folder - keeping its frontmatter contract (description, argument schema, behaviours, json-input, json-output, run-terminal) true to what the body actually does. Use when creating a new scriptable tool, when editing or debugging an existing one, when a tool's description no longer matches its behaviour, or when the user asks how a tool addon is shaped.
---

# Tool authoring (dASS)

A scriptable tool is a single file in a `tools/` folder of an addon source. Its frontmatter is a **contract with the model**: `description` is what the model reads to decide whether to call it, `argument-schema` is what it may pass, `behaviours` is what the approval policy gates. The body is the implementation.

> [!NOTE]
> A tool written in C# as a `ToolModule` is not this. That is `native-tool-authoring`.

The contract is the part that breaks silently. A body change that leaves the description alone turns a working tool into a lying one, and nothing raises. Every run of this skill ends with the frontmatter and the body telling the same story.

## Steps

### 1. Find the file, or establish that it should exist

List the `tools/` folders of the addon sources and grep for the tool name. Amending an existing tool and writing a new one are the same job past this step - the only difference is whether there is a file to read first.

*Done when:* the path is known, or the tool is established as new.

### 2. Read the contract before the body

Frontmatter first, code second. `description`, `argument-schema` and `behaviours` state what the tool promises; the body states what it does. Most faults in existing tools are visible right here, before anything is touched.

*Done when:* both have been read and any gap between them is named out loud.

### 3. Change the tool

Pick the language from **Languages** below. Keep the frontmatter and the body moving together:

- a new or changed argument → `argument-schema` moves with it
- new behaviour, or narrower behaviour → `description` moves with it
- anything new the tool touches → `behaviours` moves with it

In a short-format addon source the file name **is** the tool name, so a rename means renaming the file.

*Done when:* the body runs, and every claim in the frontmatter is true of it.

### 4. Verify as far as the situation deserves

Verification is a judgment call, not a ritual. The moves, cheapest first:

| Move | What it proves |
|---|---|
| Read it back | the frontmatter parses and the name matches the file |
| Run the body through a runner with stubbed arguments | the logic works on the inputs you chose |
| Call the tool itself | it loads, its schema accepts real arguments, and a result comes back |

Runners: `lua-execute` (Lua), `execute-python` (Python, plus `execute-python_venv_shell` for the venv), and `shell-bash` / `shell-powershell` / `shell-batch` for the shell languages (they run a command, not a file - paste the body and stub the variables in it). A runner hands you *its own* arguments, not the tool's - so stub the argument names yourself at the top of the snippet (a local table in Lua), paste the body, and watch the output. That is manual unit testing, and it catches most of what a first real call would catch.

The failure mode worth naming: claiming a tool works because the file exists. If the addon source has not picked the file up yet, the answer is "not verified yet", not "looks fine".

*Done when:* the level of checking is stated out loud, together with what it does and does not prove.

### 5. Show the result

The path, plus what was verified and by which move. The user's next action depends on that distinction.

*Done when:* the path and the verification level are on screen.

## Languages

| Engine | Extensions | Frontmatter | Runs where |
|---|---|---|---|
| Lua | `.lua`, `.alua` | `--[[` ... `]]` | every build, in-process |
| Python | `.py` | `"""` ... `"""` | Desktop build, needs a Python runtime or venv |
| Bash | `.sh` | `#---` ... `#---` | Desktop build, needs bash (Git Bash on Windows) |
| PowerShell | `.ps1` | `#---` ... `#---` | Desktop build, `pwsh` 7 or Windows PowerShell 5.1 |
| Batch | `.bat`, `.cmd` | `REM ---` ... `REM ---` | Desktop build, Windows only |

Order of preference: **Lua** - the only engine every build has, and the only one that runs in-process with the chat API. **Python** - when a library the Lua APIs cannot reach is needed, accepting desktop-only and text-only results. **Bash, PowerShell, Batch** - when the job *is* a shell command (git, a build, a system tool), or when the user already has a script.

## The frontmatter

```yaml
title: My Tool
description: Describe what this tool does and when to use it.
category: general
approval-level: policy-based
behaviours:
  - file-read
argument-schema: |
  {
    "type": "object",
    "properties": {
      "input": { "type": "string", "description": "The input to process" }
    },
    "additionalProperties": false
  }
```

- **`description` is everything the model sees** when deciding to call the tool. Write when to use it, not only what it is.
- **`argument-schema`** is a JSON Schema **written as a YAML string** - a `|` block or a quoted line. The default is `{"type":"object","additionalProperties":false}`. Every argument the body reads belongs here, each with its own description. A one-line `{...}` mapping is not a string: the parse reports a non-fatal diagnostic, the addon still loads, and the tool ends up with the default schema and nothing for the model to fill in.

  Two keys inside the schema are dASS's own rather than JSON Schema's. Both are read by the argument descriptor and **trimmed from the schema the model sees**:

  - `main: true` - marks the one argument the call is about. It becomes the rest positional of `/tool:<name> …` (`/tool:shell-bash git status --short`), and it is what an unnamed specifier literal targets. At most one argument may carry it; a second one is a load error.
  - `kind: "file" | "directory" | "fileOrDirectory"` - says the `string` is really a filesystem path (`fileOrDirectory` = one that may be either, what `fs-read_entry` takes). A path argument completes as a path in the slash command and is matched by **path segments** in a specifier rule (`src/**/*.cs`), relative to the working directory, case-insensitively on Windows. Without it the same rule would be matched as plain text.

  ```json
  "properties": {
    "path": { "type": "string", "description": "File to read", "main": true, "kind": "file" },
    "offset": { "type": "integer" }
  }
  ```

  The names matter beyond the schema: a specifier rule says `offset:10`, and saved rules live in tool changes and agent packs, so renaming a JSON argument silently changes what every saved rule means.
- **`approval-level`**: `policy-based` (the recommended default), `policy-ask-or-disallow`, `policy-approve-or-ask`, `policy-auto-approve-unless-disallowed`, `policy-auto-disallow-unless-approved`, `always-approve`, `always-ask`, `always-disallow`.
- **`behaviours`** - kebab-case slugs, as a list, a comma-separated string, or a single value; the parser also accepts snake_case and raw enum names, case-insensitively. Values:

  `file-directory-create`, `file-read`, `file-edit`, `file-delete`, `directory-read`, `directory-edit`, `directory-delete`, `semantic-memory-read`, `semantic-memory-write`, `semantic-memory-delete`, `semantic-memory-clear`, `database-read`, `database-change`, `database-custom-connect`, `read-secrets`, `access-outside-workdir`, `workdir-change`, `clipboard-write`, `clipboard-read`, `internet-access`, `long-running-task`, `execute-external-process`, `possibly-unexpected`, `run-terminal`, `user-interaction`, `agent-execution`, `addon-pack-edit`, `prompt-edit`, `script-edit`.

  What each one means is in `src/LLMDesktopAssistant/Tools/ToolBehaviour.cs`. The `scriptable` flag is added by the parser on top of whatever the tool declares.

  **This is the security-relevant field.** The approval policy gates the tool by these flags, so a tool that understates what it touches walks past the user's own auto-approve and disallow settings while looking perfectly correct.

- **`sync`** - how the tool locks the filesystem: `write` (nothing else touches files while it runs), `read` (runs beside other readers, waits out writers) or `none` (claims nothing). **The default is derived from `behaviours`**: anything that may write or cannot be predicted takes `write`, a read-only tool takes `read`, a tool with no file behaviour claims nothing. Declare it only to override that derivation - a script whose declared behaviour is coarser than its real effect, or the other way round.

  The lock is a promise, not a mechanism: a script that under-declares `behaviours` and omits `sync` serializes nothing, and two tools then race on the same file.

- **`json-input`** - how `tool_args` arrives: `auto` (the default) gives the language's native structure where it has one, `true` gives a **JSON string** the body decodes itself, `false` demands the native structure. Lua, Python and PowerShell can pass a structure; Bash and Batch cannot, so an explicit `false` there is a load-time error.
- **`json-output`** - a promise that the script also answers with JSON: `true` means all of stdout is JSON, `"<BEGIN>*<END>"` takes the text between two markers (`\*` is a literal asterisk). Available on the out-of-process engines only - Lua runs in-process and has no stdout channel, so the flag is refused there.
- **`run-terminal`** - run the script in an interactive terminal attached to the card instead of a managed process: no timeout, and the script can read from the keyboard. Cannot be combined with `json-output`.
- **`wait`** - with `run-terminal`: `true` (the default) waits for the script to exit, `false` detaches it.

- Shared by every addon kind: `description` - a missing one raises a diagnostic - plus `order`, `aliases`, `enabled` and `hidden`. `title` and `category` are localizable display strings and drive no behaviour.

## What the body gets

**Lua** - in-process on AsyncLua, so `await` works.

- `tool_args` - arguments as a table: `tool_args.input`
- `print(...)` adds an output line; `return value` becomes the structured result
- `dass.tool.current_call()` - the `tool_call` handle of the running call, or `nil` outside a call: streaming is `call:write(...)`, `call.status_icon = icon`, `call.status_title = text`, `call.progress = value` (`call.progress_min`/`call.progress_max` for the range), `call.use_markdown = true`, `call.structured = table`, `call:complete(true|false)`; attachments go through `call:append_data(...)` and `call:append_part(...)`. Icon names come from Material Icons. Docs: `print_namespace_manuals(dass.tool)`.
- `_dass_tool_ctx` - the execution context
- a runtime error returns as a failed result carrying its message
- the API documents itself in-app - `addon-info` with the name `asynclua` is the pattern the `lua-execute` tool advertises, and `manuals("<script name>")` reads the same text from Lua - and the surface lives in `src/LLMDesktopAssistant/Scripting/Lua/API/`

**Python** - an external process, from a temp `.py` written into the reserved script folder (`%LOCALAPPDATA%\.llmassist\temp\scripts`) and deleted afterwards.

- `tool_args` - arguments as a dict: `tool_args["input"]`; with `json-input: true` it is a JSON string instead
- **stdout is the return channel**: `print(...)`. Exit code 0 means success; anything else comes back as a failure with the process output attached.
- `json-output` is available, exactly as for the shell engines below
- no streaming - `dass.tool.current_call()` is Lua's API
- needs a Python runtime or virtual environment, and the Desktop build

**Bash, PowerShell, Batch** - an external process, from a temp script in the same reserved folder.

- `tool_args` - **JSON text** for Bash and Batch, which the body decodes itself (`jq`, or a `json` helper); PowerShell gets a `PSCustomObject` (`$tool_args.input`) unless `json-input: true`, which makes it JSON text too
- **stdout is the return channel**; a non-zero exit code is a failure with stderr attached
- `json-output` is available: `true` for a whole-stdout JSON, `"<BEGIN>*<END>"` for a capture between markers
- the encodings are the engine's business: UTF-8 for `.sh`, UTF-8 with a BOM for `.ps1` (5.1 needs it), an ASCII preamble plus `@echo off` for `.bat` - the author writes plain text and escapes nothing
- Batch is Windows only; a `.bat`/`.cmd` tool simply does not exist on other platforms
- `run-terminal: true` gives an interactive PTY instead of a managed process

## Where the file goes

A `tools/` folder inside an addon source: `.agents/` in a repo, `.llmassist/packs/<pack>/` for packs, `%LOCALAPPDATA%\.llmassist\` for machine-wide equipment. A tool is always a single file, and the extension picks the engine. Deciding *which* tool is worth writing at all is `equip`'s job; a tool that contradicts its own contract but is otherwise fine is a `dass-report`.

## What bites

- Frontmatter copied between engines: they do not agree on delimiters (`--[[ ]]`, `"""`, `#---`, `REM ---`).
- A `.py` tool on a build without the Python engine: nothing loads it, and the diagnostic talks about extensions rather than about the platform.
- An argument read by the body but absent from `argument-schema`: the model cannot pass it, and nothing warns.
- A `#` inside a value of a `#`-prefixed frontmatter (`.sh`, `.ps1`): YAML reads it as the start of a comment and cuts the string there. Quote the value or reword it.
- `json-output` on a Lua tool: refused at load, because Lua runs in-process and has no stdout to take a structure from.
- `run-terminal` together with `json-output`: refused at load - a terminal has no separate output channel to parse.
- `kind` is not cross-checked against `type` for a scripted tool: `{"type":"integer","kind":"file"}` is accepted and the argument then never matches a path rule. The contradiction is only refused for a tool declared in C#.

## Neighbours

- User-editable tool settings (`params-schema`, the card editor, `params` in the body): the `addon-parameterization` skill.
- The same engine table for other scriptable kinds: the `command-authoring`, `context-authoring` and `hook-authoring` skills.
