---
order: 10
description: "Addons extend dASS. This page explains what addons are, what kinds of addons exist, where their files live, how they appear in the interface and how to configure them for each agent."
tags: [addon, addons, pack, addon pack, extension, skill, sub-agent, tool, slash command, hook, template, help page]
---
# Addons

dASS can be extended without changing the program itself. The extension mechanism is called **addons**: they are ordinary files placed in special folders, and the application reads them every time it starts or when the files change.

Addons let you do things like:

- teach the assistant a repeatable procedure (for example, how to write release notes for your project) - this is a **skill**;
- create a ready-made specialist the assistant can delegate a task to - this is a **sub-agent**;
- add a new action the assistant can perform, such as counting files in a folder - this is a **tool**;
- add a command you type in the chat to do something quickly - this is a **slash command**;
- change what the assistant is told before a conversation starts - this is a **prompt context**;
- add your own local documentation page - this is a **help page**.

All of these are addons, and they are distributed in **addon packs**: an addon pack is just a folder that contains one subfolder per addon kind.

## Addon kinds at a glance

| Kind | Folder inside a pack | What it is for |
|---|---|---|
| Skills | `skills/` | Reusable procedures (`SKILL.md`). The assistant sees the skill's name and description and loads the full instructions when it needs them. See [Skills](addons/skills.md). |
| Sub-agents | `agents/` | Predefined specialist agents (`AGENT.md`). The assistant can hand a separate task to one of them. See [Sub-agents](addons/sub-agents.md). |
| Memory blocks | `memory/` | Long-term storage for facts and logs (`BLOCK.md`), attachable to agents. See [Memory blocks](addons/memory-blocks.md). |
| Tools | `tools/` | Scriptable tools the model can call, just like the built-in tools. See [Tools](addons/tools.md). |
| Slash commands | `commands/` | Commands you type at the start of a message (`/skill:name`, `/tool:name`, or your own command). See [Slash commands](addons/commands.md). |
| Prompt contexts | `context/` | Small scripts that add a section or a note to the instructions sent to the model. See [Prompt contexts](addons/prompt-contexts.md). |
| Templates | `templates/` | Reusable prompt templates (LLT files) for personas, specializations, components, skills and sub-agents. See [Templates](addons/templates.md). |
| Lua scripts | `scripts/lua/` | Shared AsyncLua libraries and namespaces for Lua tools, commands, contexts and hooks. See [Lua scripts](addons/lua-scripts.md). |
| Hooks | `hooks/` | Handlers that run when particular events happen in a chat or during a tool call. See [Hooks](addons/hooks.md). |
| Help pages | `help/` | Markdown pages that appear in the built-in help viewer and can also be read by agents. See [Help pages](addons/help-pages.md). |

dASS uses **AsyncLua** as its Lua engine - an extended Lua with `async`/`await` support. When this help says "Lua" about scripts and scriptable addons, it means AsyncLua.

The assistant also uses built-in tools, tools from MCP servers and skills or sub-agents created from templates. They appear in the same lists in the interface as addons from files, so you do not need to treat them differently when configuring an agent.

## What an addon pack looks like

An addon pack is a folder with one subfolder for each kind of addon you want to include. You do not have to use every folder - a pack can contain only the kinds you need:

```
my-pack/
  pack.json
  skills/release-notes/SKILL.md
  agents/researcher.md
  memory/project-notes/BLOCK.md
  tools/count-files.lua
  commands/release-notes.py
  help/release-notes.md
```

The name of the subfolder tells dASS what kind of addon the file is. For scriptable addons (tools, commands, prompt contexts and hooks), the file extension tells which language the file is written in.

Skills and sub-agents can be stored in two ways:

- as a folder with a fixed file inside, for example `skills/<name>/SKILL.md` or `agents/<name>/AGENT.md`;
- or as a single file, for example `skills/<name>.md` or `agents/<name>.md`.

Both `.md` and `.mdx` files are accepted. If both forms exist for the same addon name, the folder form is used.

A tool, command, prompt context or hook is always a single file in its folder. Help pages can be placed anywhere inside `help/`, including nested folders, and images used by them can live in an `assets/` folder.

An addon pack can optionally contain a `pack.json` file with the pack's name, description, version and other information. See [Addon packs](addons/packs.md) for where packs are looked for, how to add your own folders and how to turn packs on and off.

Most addon files begin with a small settings block called **frontmatter**. It is written between two lines of `---` at the very top of the file and uses the YAML format. For example:

```markdown
---
name: release-notes
description: Prepare release notes from the git history of the current working directory.
---
# Release notes

1. Run `git log --oneline <last-tag>..HEAD`.
2. Group the commits into Added, Changed and Fixed.
```

The settings in frontmatter tell dASS and the model what the addon is for. The text after the second `---` is the actual content of the addon. The full list of common fields is in [Common frontmatter fields](authoring/frontmatter.md).

If two addon packs or folders contain an addon with the same name, dASS uses one version of it instead of showing both. Which one it uses depends on where the packs came from, and some built-in addons cannot be replaced by a file with the same name.

## Working with addons in the interface

Open **Chat settings → Addons** to see the addons that dASS has found. This section has a page for each kind - for example **Skills**, **Sub-Agents** or **Tools** - and each page shows the addons as cards.

On these pages you can:

- search addons by name, description or tag;
- change how the list is grouped: as a flat list, by category or by addon pack;
- click a tag to filter by it;
- see whether an addon loaded successfully or has a problem (the problem is shown on its card);
- open a file addon in your text editor, show it in the file explorer or delete it.

For skills, sub-agents and tools, the page under **Chat settings → Addons** is a catalogue: it shows what exists, but the switches that control whether an addon is used belong to each agent. To configure an addon for a particular agent, open **Chat settings → <agent name> → Skills / Sub-Agents / Tools**. There you choose which addons that agent uses and how they are shown to it.

Slash commands and other addons that apply to the whole chat are configured directly on their page under **Chat settings → Addons**.

### What the switches on a card mean

An editable card usually has these controls:

- **Enabled** - turns the addon on or off for this agent. The switch on the page itself turns the whole kind on or off for the agent at once.
- **Visibility** - controls how much of the addon the assistant sees in its instructions. The options are:
  - **Listed in full** - the assistant sees the addon's name and description, and for kinds that have a body (such as skills), the body too when the kind's settings include it;
  - **Announced by name** - the assistant sees only the addon's name;
  - **Depending on the prompt mode** - the addon is announced by name when the agent uses the hybrid prompt mode, and is not announced in other modes;
  - **Not announced** - the addon is not mentioned in the instructions. For kinds that support it, the assistant can still find the addon through addon search if it looks for it.
- **Parameters** - appears when the addon has settings that you can change, such as a threshold or a field to fill in. The values are saved with the agent's settings (or with the chat settings, depending on where the card is), start from the addon's defaults, and the editor is opened the first time you expand the section.
- **Footprint** - shows an estimate of how many tokens the addon takes in the instructions sent to the model at each visibility level. The number is only an estimate and should be used to compare addons, not as an exact measurement.
- For file addons, there are also actions to open the file, show it in the explorer and delete it.

Settings are inherited: a value can be set for the whole **Application**, for a **Chat profile**, or for a single **Agent**. The inheritance selector on each settings page chooses which level the current value comes from, so you can set a convenient default for all chats and change it only for the agent that needs something different.

## Problems with addon files

If dASS cannot read an addon file, the addon still appears in the card list, but with a diagnostic message on its card, and it is not offered to agents. You will not see it in addon search or in command lists.

The most common problems are:

- the file has no frontmatter block;
- the frontmatter has no `name` or `description`;
- the `name` does not match the folder or file name;
- the YAML in the frontmatter has a syntax error;
- the `icon` value is not a known icon name (this one does not produce a diagnostic: the icon renders as a red fallback glyph - see [Icons](developers/icons.md));
- the `argument-hint` or `params-schema` field is written incorrectly;
- a script declares a feature that its language does not support.

Open the addon's card to read the diagnostic and fix the file. After saving the file, the next message in the chat will already use the corrected version.

## Reloading addons

dASS watches addon files and picks up your changes without restarting the application. If you edit an addon file in a text editor and save it, the next message you send in the chat uses the new version.

If the assistant itself creates or changes an addon file while you are talking to it, the change is picked up at the end of the assistant's current step: when the assistant finishes the batch of tool calls it is working on, the addons are reloaded and the new version becomes available. If a Lua script needs the newly written addon inside the same run, it can call `dass.addon.reload()` once after the last write to make it visible immediately.

`/addon-reload` (short form `/reload`) is an emergency command, not something you need in normal work. It forces dASS to rescan the addon folders from disk and reload every addon. Use it when a change is not noticed, or when a newly created pack folder has not appeared. It does not start a reply from the assistant and its message is not shown to agents.

`/lua-reset` (short form `/luareset`) is about Lua only: it resets the chat's AsyncLua environment and loads the Lua scripts again. It does not reload other kinds of addons. Use it when a Lua script has changed or broken the shared Lua environment. It does not start a reply from the assistant.

The **Refresh** button on an addon page in the settings rescans the disk for addons of that kind.

## If you are an agent

To add or change an addon, write the file into the right folder of an addon source:

- `.agents/` or `.llmassist/` inside the working directory, for addons that belong to the current project;
- `.agents/packs/<pack>/` (or `.llmassist/packs/<pack>/`) for a pack of its own;
- `%LOCALAPPDATA%\.llmassist\` for addons available on the whole machine.

After writing files, the changes are picked up when your current step ends. If you need the new addon in the same run, call `dass.addon.reload()` once from Lua after the last write. Then check that the addon is found through `addon-search` and inspect it with `addon-info` before relying on it.

Each kind page in this section describes its files and settings. The full reference for authors - every frontmatter field, argument format and language detail - lives in the `authoring/` section of this help.

## See also

- [Addon packs](addons/packs.md) - where packs are kept and how to add your own.
- [Skills](addons/skills.md) - reusable procedures for the assistant.
- [Sub-agents](addons/sub-agents.md) - predefined specialist agents.
- [Memory blocks](addons/memory-blocks.md) - long-term storage for facts and logs.
- [Tools](addons/tools.md) - scriptable tools the model can call.
- [Slash commands](addons/commands.md) - commands you type in the chat.
- [Prompt contexts](addons/prompt-contexts.md) - sections and scripts that shape the prompt.
- [Templates](addons/templates.md) - LLT prompt parts for agents.
- [Lua scripts](addons/lua-scripts.md) - shared AsyncLua libraries for the chat.
- [Hooks](addons/hooks.md) - scripts that react to chat and tool events.
- [Help pages](addons/help-pages.md) - markdown pages for the help viewer and for agents.
- [Authoring addons](authoring.md) - how to write addons yourself or ask an agent to write them.
- [For developers](developers.md) - the icon reference and the other shared format manuals.
