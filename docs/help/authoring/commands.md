---
order: 150
description: "Authoring scriptable slash commands: commands/ file format, argument-schema hint and DSL, generate, model-facing, namespaces, body contract in Lua, Python and shell languages, and common mistakes."
tags: [authoring command, command file, commands/, argument-schema, generate, model-facing, namespaces, lua, python, asyncLua]
---
# Authoring slash commands

This page is the complete contract for a scriptable command file. For what a command is and how users type it, see [Slash commands](../addons/commands.md). Common fields such as `title`, `category`, `tags`, `icon`, `order`, `aliases`, `enabled` and `visibility` are described in [Common frontmatter fields](frontmatter.md).

## File and language

A scriptable command is always a single file: `commands/<name>.<ext>` in an addon pack. There is no folder form. The command name is the file name without the extension, and the `name` field in frontmatter must equal it.

The extension chooses the language and the frontmatter comment style:

| Extension | Language | Frontmatter | Runs where |
|---|---|---|---|
| `.lua`, `.alua` | Lua (AsyncLua) | `--[[` ... `]]` | Every build |
| `.py` | Python | `"""` ... `"""` | Desktop build |
| `.sh` | Bash | lines with `#` before `---` (`#---`) | Desktop build |
| `.ps1` | PowerShell | lines with `#` before `---` (`#---`) | Desktop build |
| `.bat`, `.cmd` | Batch | lines with `REM ` before `---` (`REM ---`) | Windows only |

Lua commands run on **AsyncLua**, an extended Lua with `async`/`await` support; `await` works in the body. Lua is the preferred language: it works in every build and has the chat API for changing the message.

```lua
--[[
description: Lists the uncommitted changes and adds a summary to the message.
argument-schema: '[path]'
generate: false
--]]
local path = command_args.positionals[1] or "."
local h = process.exec("git", { "status", "--short" }, { cwd = path })
if h then await h:wait(); print(h:stdout()) end
```

## Fields

| Field | What it means |
|---|---|
| `description` | Shown in the command list, on the command card and in addon search. A command is never sent to the model, so this description is for the user and for agents that read the command catalogue, not for the model's decision. |
| `argument-schema` | The arguments the command accepts. It is **not** a tool's JSON Schema. It comes in two shapes: a compact hint string or a structured mapping. See below. |
| `generate` | `true` (default) leaves the user's send action as it is; `false` means the command does not start a reply from the assistant. A command can only lower the send action, never start a reply the user did not ask for. |
| `model-facing` | How the model sees the message: `raw` (default) shows it as typed; `neutral` shows only `/name` instead of the typed command and arguments; `hidden` hides the command content entirely, while content the command added still reaches the model. |
| `namespaces` | Extra qualifiers for the command token, for example a pack name. The source pack name is appended automatically. The bare `/name` still resolves when it is unambiguous. |
| `params-schema` | Declares user settings for the **Parameters** block on the command card. The body reads them through `params`. See [Common frontmatter fields](frontmatter.md). |
| `json-input` | How `command_args` is passed: `auto` (default, native structure), `true` (JSON string), `false` (requires a native value). Bash and Batch always get JSON text, so `false` is not allowed there. |
| `json-output` | `true` means all stdout is the structured JSON result; `"<BEGIN>*<END>"` extracts it from noisy output. Available for Python and shell languages, not for Lua. |
| `run-terminal` | Runs the script in an interactive terminal attached to the message. Cannot be combined with `json-output`; a terminal script cannot answer with a structured part. |
| `wait` | Only with `run-terminal`: `true` (default) waits for the script to exit, `false` detaches it. |

## `argument-schema` forms

The parser distinguishes the two forms by the YAML type of the value.

### Compact hint (string)

The same bracket grammar as a skill's `argument-hint`:

- `<name>` - required positional;
- `[name]` - optional positional;
- `[name...]` - rest argument that takes the remaining text;
- `[name:$a|b]` - choices, checked strictly;
- `[name:%description]` - description.

Combine them inside one pair of brackets as needed, and escape `]`, `>`, `|`, `:`, `%`, `$` and `\` with a backslash. A required rest argument and a second rest argument are not allowed. Named `key=value` arguments cannot be declared in a hint.

### Structured mapping (DSL)

The mapping form is the only way to declare keyed arguments, default values and argument types:

```yaml
argument-schema:
  positionals:
    - name: title
      description: Short title, a single token.
      required: true
  keyed:
    level:
      description: Severity.
      type: choice
      choices: [info, warn, error]
      default: info
    weight:
      description: A number.
      type: number
      default: "1"
    pin:
      description: A flag.
      type: boolean
      default: "true"
    tag:
      description: A free-form tag, absent when not given.
      type: string
  rest:
    name: text
    description: The free-form note body.
```

Per-argument fields:

- `name` - for positionals and the rest argument; a keyed argument is named by its map key;
- `description` - shown in the argument list;
- `required` - whether the argument is required;
- `default` - a **string**; it is converted to the argument's type but not validated;
- `type` - `string`, `boolean`, `number` or `choice`;
- `choices` - for `choice`, the list of allowed values.

Argument values arrive converted: `choice` and `string` as a string, `number` as a number, `boolean` as a boolean. An argument neither supplied nor defaulted is absent in the body. A `choice` value outside the list blocks sending before the command runs.

### How arguments are parsed on the command line

- Positional arguments come before the first declared key. Use `'...'` or `"..."` to group text with spaces; quotes are removed. Inside double quotes, `\` escapes a quote.
- A `key=value` segment is a keyed argument only when the command declares that key. A value without quotes runs until the next declared key, so it may contain spaces. A quoted value is bounded by its quotes only when nothing follows it but whitespace.
- **Keyed arguments must come last.** Everything before the first declared key is positionals and the rest tail; everything from the first declared key on is keyed. Putting a key before free text truncates the positionals and the rest.
- A rest argument takes the remaining text verbatim, quotes included.

## What the body receives and returns

### Lua (AsyncLua)

The body runs on AsyncLua (`await` works) and has no stdout channel. It receives:

- `command_args` - a table `{ positionals = {...}, keyed = {...}, rest = "...", raw = "..." }`. With `json-input: true` it is a JSON string to decode.
- `params` - the user's settings if `params-schema` is declared.
- The application chat API: `dass.chat` gives access to the current chat, and `dass.command.context.get_message()` returns the message the command ran on. With the message handle you can change `content`, set an `error`, mark it disabled for agents, append parts (text chips, attachments, terminal surfaces) and read the fields of the message.
- `dass.chat.queue(...)` and `dass.chat.stop()` are the only chat-control calls a command may make. Calls that start or rewrite a turn (send, regenerate, edit, switch branch, delete, flush and similar) are not allowed from a command, because they would cancel the command's own turn.
- A part is one table passed to `append_part`: `title`, `icon` (an icon reference - see [Icons](../developers/icons.md)), `color` (hex string), `content` (text that joins the model-facing content), `attachment`, `visible`, `temporary` and `replacement_key` (updates a part already carrying that key instead of adding another).
- The Lua chunk may return `false` to stop the assistant's reply for this run, or `true`/nothing to keep the frontmatter's `generate` value. Throw `error(...)` when the run failed; that shows an error on the message, while `return false` is a silent clean stop.
- `process.run_terminal(command, [args], { cwd, env })` raises an interactive terminal and returns a handle. The handle is not attached automatically: pass it to an `append_data` of the message or chat. `term:wait()` returns the exit code; `term:text()`, `term:write(...)`, `term:write_line(...)` and `term:kill()` drive it.

### Python, Bash, PowerShell, Batch

The body receives `command_args` (a dictionary in Python, a `PSCustomObject` in PowerShell unless `json-input: true`, JSON text in Bash and Batch) and `params`.

- **stdout is the result.** Plain stdout becomes one content part on the message. A non-zero exit code becomes the message error. Python and shell commands have no chat API.
- With `json-output` the script answers with a JSON object instead: `part` (`title`, `icon`, `content`), `generate`, `effect` and `error`. This is the command contract, not the tool contract.
- With `run-terminal: true` the script runs in a terminal attached to the message; `wait: false` detaches it.

## Checking and common mistakes

After editing the file, save it. The change is picked up without a restart (or at the end of the assistant's current step if the assistant wrote it). Check the card in **Chat settings → Addons → Commands** for diagnostics, then type the command in the chat and check the message and the completion popup.

For a diagnostic view of a written addon, call `addon-info` with the addon name: it says explicitly when the addon is absent from the addon set (a disabled pack or a file outside the scanned folders), when it has a fatal diagnostic, and when it is disabled for the agent - and it shows the addon's diagnostics, fatal or not.

Common mistakes:

- **`name` does not match the file name.** The command may load under the wrong name and `/name` stops resolving.
- **Keyed arguments placed before free text.** The positionals and the rest are silently swallowed.
- **`argument-schema` copied from a tool.** The shape is wrong and the arguments parse to nothing. A tool's schema is JSON Schema; a command's is a hint or the DSL mapping above.
- **A `: ` (colon-space) inside a YAML description in the mapping.** It can break frontmatter parsing; prefer `-` or quotes.
- **Expecting the model to see `description`.** A command is never exposed to the model as a command; the model sees only the message it produced.
- **Expecting Python or shell to reach the chat.** Only Lua has `dass.chat` / `dass.command`; Python and shell commands can only print or answer with JSON.
- **A shell command using the tool's JSON shape** (`status`/`result`/`structured`): nothing renders, because a command expects `part`/`generate`/`effect`/`error`.
- **`#` inside a value in `#`-prefixed frontmatter.** YAML starts a comment and cuts the value; quote or reword it.
- **Returning a boolean from Python** as if it were the Lua contract. Only the Lua body's return value lowers generation; Python uses `generate` or the JSON result.
- **A Lua command that appends a call as the last item of a table constructor.** In AsyncLua a function call at the end of a table constructor expands into extra elements; assign the value to a local first.
- **`run-terminal` without waiting or attaching.** The terminal process outlives the command if you do not wait for it, and a terminal handle that is never passed to `append_data` has no UI.

## See also

- [Slash commands](../addons/commands.md) - how users type and use commands.
- [Common frontmatter fields](frontmatter.md) - fields shared by all addons, including `params-schema`.
- [Authoring tools](tools.md) - tools are similar, with JSON Schema arguments.
- [Authoring addons](../authoring.md) - where addon files go and how to check them.
