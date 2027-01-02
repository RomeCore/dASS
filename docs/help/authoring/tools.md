---
order: 140
description: "Authoring scriptable tools: tools/ file format, argument-schema, behaviours, approval-level, sync, json-input, json-output, run-terminal, params-schema and what the body receives and returns."
tags: [authoring tool, tool file, tools/, argument-schema, behaviours, approval-level, json-input, json-output, run-terminal, lua, python, asyncLua]
---
# Authoring tools

This page is the complete contract for a scriptable tool file. For what a tool is and how it behaves in the interface, see [Tools](../addons/tools.md). Common fields such as `title`, `category`, `tags`, `icon`, `order`, `aliases`, `enabled` and `visibility` are described in [Common frontmatter fields](frontmatter.md).

## File and name

A scriptable tool is a single file in `tools/<name>.<ext>` inside an addon pack. The tool name is the file name without the extension. The extension chooses the language, the frontmatter comment style and where the script can run:

| Extension | Language | Frontmatter | Runs where |
|---|---|---|---|
| `.lua`, `.alua` | Lua (AsyncLua) | `--[[` ... `]]` | Every build |
| `.py` | Python | `"""` ... `"""` | Desktop build; needs a Python runtime or virtual environment |
| `.sh` | Bash | lines with `#` before `---` (`#---`) | Desktop build; needs bash (Git Bash on Windows) |
| `.ps1` | PowerShell | lines with `#` before `---` (`#---`) | Desktop build; `pwsh` 7 or Windows PowerShell 5.1 |
| `.bat`, `.cmd` | Batch | lines with `REM ` before `---` (`REM ---`) | Windows only |

Lua files run on **AsyncLua**, an extended Lua with `async`/`await` support, so `await` is available in the body. Lua is the preferred language because it works in every build and has the application API.

```lua
--[[
description: Counts the entries of a directory and reports how many there are.
argument-schema: |
  {"type":"object","properties":{"path":{"type":"string","description":"Directory to count","main":true}},"required":["path"]}
behaviours:
  - directory-read
--]]
local count = #fs.list(tool_args.path)
print(("%d entries"):format(count))
```

## Fields

| Field | What it means |
|---|---|
| `description` | What the model reads when deciding whether to call the tool. Describe what the tool does and when to use it. For scriptable addons a missing description produces a diagnostic. |
| `argument-schema` | A JSON Schema written as a YAML **string**: a `|` block or a quoted line. The default is `{"type":"object","additionalProperties":false}`. Put every argument the body reads into the schema, each with a description. |
| `behaviours` | The tool's possible effects. The confirmation rules use these flags. See the list below. |
| `approval-level` | The tool's default confirmation rule: `policy-based` (default), `policy-ask-or-disallow`, `policy-approve-or-ask`, `policy-auto-approve-unless-disallowed`, `policy-auto-disallow-unless-approved`, `always-approve`, `always-ask`, `always-disallow`. |
| `sync` | How the tool waits for other file operations: `write`, `read` or `none`. When omitted, it is derived from `behaviours`: a tool that may write or whose effect is unpredictable takes `write`, a read-only tool takes `read`, a tool with no file behaviour takes `none`. |
| `json-input` | How `tool_args` is passed: `auto` (default, native structure for the language), `true` (a JSON string the body decodes), `false` (requires a native value). Bash and Batch always receive JSON text, so `false` is not allowed there. |
| `json-output` | `true` means all stdout is JSON; `"<BEGIN>*<END>"` extracts the JSON between markers. The pattern must contain exactly one unescaped `*`; a literal asterisk is written `\*`. Available for Python and shell languages, not for Lua. |
| `run-terminal` | Runs the script in an interactive terminal attached to the tool card: no timeout, keyboard input works. Cannot be combined with `json-output`. |
| `wait` | Only with `run-terminal`: `true` (default) waits for the script to exit, `false` detaches it. |
| `params-schema` | Declares settings for the **Parameters** block on the tool card. The body reads them through `params`. See [Common frontmatter fields](frontmatter.md) for the schema format. |

### `argument-schema` details

The argument schema is a JSON Schema object, written as a YAML string. Two keys inside the schema are dASS-specific:

- `main: true` marks the one main argument. When the user runs `/tool:<name> <value>`, the value is passed to this argument.
- `kind: "file" | "directory" | "fileOrDirectory"` marks a string argument as a filesystem path. Path completion uses this and specifier rules treat the value as a path rather than plain text.

Example:

```json
{
  "type": "object",
  "properties": {
    "path": { "type": "string", "description": "File to read", "main": true, "kind": "file" },
    "offset": { "type": "integer", "description": "First line to read" }
  },
  "required": ["path"],
  "additionalProperties": false
}
```

### `behaviours` values

Write the flags as a YAML list, a comma-separated string or a single value:

`file-directory-create`, `file-read`, `file-edit`, `file-delete`, `directory-read`, `directory-edit`, `directory-delete`, `semantic-memory-read`, `semantic-memory-write`, `semantic-memory-delete`, `semantic-memory-clear`, `database-read`, `database-change`, `database-custom-connect`, `read-secrets`, `access-outside-workdir`, `workdir-change`, `clipboard-write`, `clipboard-read`, `internet-access`, `long-running-task`, `execute-external-process`, `possibly-unexpected`, `run-terminal`, `user-interaction`, `agent-execution`, `addon-pack-edit`, `prompt-edit`, `script-edit`.

This is the security-relevant field: if the tool does something not listed here, it may pass through the user's automatic approval rules while doing more than declared.

## What the body receives and returns

The body receives:

- `tool_args` - the invocation arguments from the model: a Lua table (`tool_args.path`), a Python dictionary (`tool_args["path"]`), a PowerShell object (`$tool_args.path`), or JSON text for Bash and Batch. With `json-input: true` Lua, Python and PowerShell also receive a JSON string.
- `params` - the user's settings from `params-schema`, when the schema is declared. This is separate from `tool_args`. If no schema is declared, `params` is not present.

**Lua (AsyncLua)** - in-process, `await` works:

- `print(...)` adds an output line; `return` returns the tool result.
- `dass.tool.current_call()` returns the `tool_call` handle of the running call (or `nil` outside a call) and allows live output: `call:write(...)`, `call.status_icon = icon` (an icon reference - see [Icons](../developers/icons.md)), `call.status_title = title`, `call.progress = current` (`call.progress_min`/`call.progress_max` for the range), `call.use_markdown = true`, `call:complete(true)`.
- A runtime error becomes a failed tool result with the error message.
- Lua has no stdout channel and no terminal, so `json-output` and `run-terminal` are refused for Lua files.

**Python, Bash, PowerShell, Batch** - external processes:

- **stdout is the result channel.** Exit code `0` means success; any other code is a failure with the output or error text attached.
- With `json-output: true`, the whole stdout must be JSON. With a marker pattern such as `"<BEGIN>*<END>"`, dASS extracts the JSON between the markers.
- Streaming (`dass.tool.current_call()`) and the application chat API are available only in Lua.
- Python needs a Python runtime or virtual environment and the Desktop build.

**Encodings:** write `.py` and `.sh` as UTF-8 without a BOM; write `.ps1` as UTF-8 **with** a BOM (Windows PowerShell 5.1 reads a BOM-less `.ps1` using the system ANSI code page). Batch files are written with an ASCII preamble so Cyrillic arguments survive any code page.

## Checking and common mistakes

After editing the file, save it. The change is picked up without a restart (or at the end of the assistant's current step if the assistant wrote the file). Check the card in **Chat settings → Addons → Tools** for diagnostics, then call the tool from the chat with `/tool:<name> ...` or ask the assistant to use it.

For a diagnostic view of a written addon, call `addon-info` with the addon name: it says explicitly when the addon is absent from the addon set (a disabled pack or a file outside the scanned folders), when it has a fatal diagnostic, and when it is disabled for the agent - and it shows the addon's diagnostics, fatal or not.

Common problems:

- **Wrong frontmatter marker for the language.** Lua uses `--[[` ... `]]`, Python `"""` ... `"""`, Bash/PowerShell `#---`, Batch `REM ---`. Copying frontmatter between languages breaks the file.
- **`argument-schema` is a YAML mapping instead of a string.** A bare `{...}` is ignored; use a `|` block or quotes.
- **An argument is read by the body but is missing from the schema.** The model cannot pass it, and nothing warns.
- **`#` inside a value in Bash or PowerShell frontmatter.** YAML treats it as a comment and cuts the string. Quote the value or reword it.
- **`json-output` or `run-terminal` on a Lua tool.** Refused at load: Lua has no stdout channel or terminal.
- **`run-terminal` together with `json-output`.** Refused at load: a terminal has no separate output to parse.
- **`json-input: false` on Bash or Batch.** Refused at load: these languages always receive JSON text.
- **The tool is not offered to a model.** The tool is turned off or hidden for that agent, or its card has a diagnostic.

## See also

- [Tools](../addons/tools.md) - what a tool is and how to use and configure it.
- [Common frontmatter fields](frontmatter.md) - fields shared by all addons, including `params-schema`.
- [Authoring slash commands](commands.md) - how `/tool:<name>` builds arguments.
- [Authoring addons](../authoring.md) - where addon files go and how to check them.
