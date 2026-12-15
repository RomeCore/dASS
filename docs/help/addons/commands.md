---
order: 60
description: "Slash commands are user-typed /tokens at the start of a message that run an action: built-in commands, scriptable command files in commands/, and commands derived from skills, sub-agents and tools."
tags: [slash command, slash commands, command, commands, /skill, /agent, /tool, /addon-reload, addon]
---
# Slash commands

A **slash command** is a short token you type at the very start of a chat message. It looks like `/skill:release-notes`, `/agent:researcher` or `/tool:fs-read`. When you send the message, dASS runs the command's action before the message reaches the model, and the command may change the message.

Slash commands are **for the user only**. The assistant never sees a slash command as a command and cannot run one; the model only ever sees the message the command produced. This is why commands are a good way to do things you want to trigger yourself: insert a skill, launch a sub-agent, run a tool or reload the addons.

## Where commands come from

There are three kinds of commands, and the same order decides which one wins if two commands have the same name:

| Source | Priority | What it is |
|---|---|---|
| **Native** | Highest | Commands built into the application. |
| **Scriptable** | Middle | One file per command in a pack's `commands/` folder. |
| **Derived** | Lowest | One command for each available skill, sub-agent or tool. |

### Built-in commands

These commands work without any addons:

| Command | What it does |
|---|---|
| `/addon-reload` (short form `/reload`) | Emergency command: forces dASS to rescan the addon folders from disk and reload every addon. Normally not needed, because addon changes are picked up automatically. Does not start a reply from the assistant and its message is not shown to agents. |
| `/lua-reset` (short form `/luareset`) | Resets the chat's AsyncLua environment and loads every Lua script again. Affects Lua only; other addons are not reloaded. Does not start a reply from the assistant and its message is not shown to agents. |
| `/call <agent>` | Forces the chat to ask the named chat agent on the next turn, bypassing the execution stages and the router. |

### Derived commands

For every available skill, sub-agent and tool, dASS creates a command automatically:

| Command | Created for | What it does |
|---|---|---|
| `/skill:<name> [arguments]` | A skill with `user-invocable: true` (the default) | Adds the full skill body to your message. Arguments you type after the command are replaced into the body where the skill uses them, and a note about the skill's folder is added. |
| `/agent:<name> <message> [wait=true\|false]` | A sub-agent | Launches the sub-agent, just like the `agent-callsub` tool. By default `wait` is `true`: dASS waits for the sub-agent and adds its last message to your message. With `wait=false` the command returns immediately and the sub-agent keeps working in the background. |
| `/tool:<name> [main-argument] [key=value ...]` | Any tool available in the chat (built-in, MCP or scriptable) | Runs the tool as if you had called it yourself. No confirmation is asked, and the tool's card appears on your message. The command does not start a reply from the assistant. You can use any tool available in the chat, even one that no agent has enabled. |

For example:

```
/skill:release-notes since v1.2
```

inserts the `release-notes` skill into the message with `since v1.2` available as the arguments, and

```
/tool:fs-read path=README.md
```

runs the file-read tool on `README.md`.

### Scriptable commands

A scriptable command is your own command stored in a file in the `commands/` folder of an addon pack. It is always a single file: `commands/<name>.<ext>`. There is no folder form.

The file extension chooses the language: `.lua` and `.alua` for Lua on AsyncLua (works in every build), `.py` for Python (Desktop build), `.sh` for Bash (Desktop build), `.ps1` for PowerShell (Desktop build), `.bat` and `.cmd` for Batch (Windows only).

A simple Lua command looks like this:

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

The block inside the comments is the frontmatter that describes the command; the code after it is the command's body and runs when you send the command. The full file format - every frontmatter field, argument schema forms, the body contract in each language and common mistakes - is described in [Authoring slash commands](../authoring/commands.md).

## How to type and use a command

- The `/` must be the first non-whitespace character of the message. The command token ends at the first space; everything after it is the command's arguments.
- To send a message that starts with a literal `/` and is not a command, type `//` at the beginning. dASS removes the first slash and sends the rest as plain text. If slash commands are turned off in the chat, a leading `/` is treated as plain text.
- A command can be written as a short name (`/skill:release-notes`), with a qualifier (`/skill:my-pack:release-notes`) or with several qualifiers (`type:pack:name`). Qualifiers can be omitted while the command name is unambiguous. They are not case-sensitive and their order does not matter.
- If two commands match the same token, dASS picks one by this order: an exact name beats an alias; then a built-in command beats a scripted one, which beats a derived one; then the command with the smaller `order` field wins. If a command is shadowed by another, the autocomplete list marks it and asks you to add a namespace to select it.
- While you type a command, dASS shows a list of matching commands (use ↑ and ↓ to move, Tab to accept, Esc to close), a preview of the completed command and colour highlighting: known, unknown or ambiguous.
- Arguments are separated by spaces. Use `'...'` or `"..."` to group text that contains spaces; the quotes are removed. Inside double quotes, `\` escapes a quote. A `key=value` pair is treated as a named argument only if the command declares that key; a value without quotes continues until the next declared key, so it may contain spaces. Positional arguments go before the first key.
- If the command is unknown, a required argument is missing, an argument value is not allowed or the arguments cannot be parsed, the message is not sent and the error is shown. If the command fails while running, the message stays in the chat and the error is shown on it.
- Some commands stop the message from starting a reply from the assistant: `/addon-reload`, `/lua-reset` and `/tool:`. `/skill:` and `/agent:` leave the send action as it was.

## Configuring commands

Open **Chat settings → Addons → Commands** to see the commands and their settings:

- **Enable slash commands** is a switch for this chat. When it is off, a leading `/` is not recognized as a command and is sent as plain text.
- The page lists every available command as a card. You can search by name, description or tag, filter and group the list, and see the command's source, token, arguments and aliases.
- For file commands, you can open the file in the editor, show it in the file explorer or delete it.
- Each command can be turned on or off individually. The inheritance selector on the page chooses whether these settings come from the application or from the chat profile. The **Enable slash commands** switch applies to this chat only and is never inherited.

If your command files are in an unusual folder, connect it in **Chat settings → Addons → Additional Sources per Type → Commands**.

## If a command does not work

| Problem | What to do |
|---|---|
| Unknown command | Check the spelling. If several commands have similar names, look at the autocomplete list and use a namespace to select the right one. |
| The command is marked as shadowed | Another command with the same name exists. Add a namespace, for example `/skill:my-pack:release-notes`. |
| Arguments are rejected | Check the argument hint shown in the command list and make sure required arguments are present and values are allowed. |
| The command does nothing | The command may be turned off in **Chat settings → Addons → Commands**, slash commands may be turned off, or the command file may have a problem shown on its card. |

## If you are an agent

An agent cannot run a slash command and does not need to: skills, sub-agents and tools can be used directly (`skill-load`, `agent-callsub`, calling a tool by name). To tell the user which command exists, use `addon-search` and `addon-info` for kind **Slash commands**: the list shows built-in and scripted commands (not the derived ones, which belong to their own addon) with the exact `/token`, argument shape and aliases. Quote the token exactly.

To create a scriptable command, write `commands/<name>.<ext>` in an addon source. After writing the file, the change is picked up when your current step ends; if you need it in the same run, call `dass.addon.reload()` once from Lua after the last write. Then check that the command appears in `addon-search`.

The complete file format, argument schema and body contract are described in [Authoring slash commands](../authoring/commands.md).

## See also

- [Addons](../addons.md) - what addons are and how to configure them.
- [Addon packs](packs.md) - where command files are found.
- [Skills](skills.md) - reusable procedures for the assistant.
- [Sub-agents](sub-agents.md) - predefined specialist agents.
- [Tools](tools.md) - scriptable tools the model can call.
- [Authoring slash commands](../authoring/commands.md) - how to write a command file.
