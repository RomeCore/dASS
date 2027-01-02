---
order: 100
description: "Authoring addons for dASS: where to put addon files, how they are checked and reloaded, and links to the complete contract for each addon kind."
tags: [authoring, create addon, write addon, addon file, frontmatter, pack, skill, sub-agent, tool, slash command]
---
# Authoring addons

This section is about **writing** addons: what files to create, which fields they need and how to check that they work.

The [Addons](addons.md) section is the user manual: it explains what each kind of addon is for, how it behaves in a chat and how to configure it in the interface. This section is the author reference: it contains the complete file formats, field rules and examples. If you only want to use or enable an existing addon, start with [Addons](addons.md). If you want to create a new one - by hand or with the help of an agent - read the page for that kind here.

## Where addon files go

An addon is a file in the right kind folder of an addon source. An addon source can be:

- `.agents/` or `.llmassist/` inside the working directory - for addons that belong to the current project;
- `.agents/packs/<pack>/` (or `.llmassist/packs/<pack>/`) in the working directory or the user profile - for an addon pack;
- `%LOCALAPPDATA%\.llmassist\` - for addons available on the whole machine.

For example, a project pack that contains one of each kind could look like this:

```
my-pack/
  pack.json
  skills/release-notes/SKILL.md
  agents/researcher.md
  memory/project-notes/BLOCK.md
  tools/count-files.lua
  commands/release-notes.lua
  context/git-branch.lua
  hooks/guard-delete.lua
  templates/persona.llt
  scripts/lua/helpers.lua
  help/release-notes.md
```

The folder name chooses the addon kind. For scriptable addons, the file extension chooses the language and the frontmatter comment style. See [Addon packs](addons/packs.md) for how packs are found and enabled.

## The contract for each kind

The common fields that every addon can have are described once in [Common frontmatter fields](authoring/frontmatter.md). Fields that belong to a single kind are described on that kind's page:

| Kind | Authoring page | User guide |
|---|---|---|
| Skills | [Authoring skills](authoring/skills.md) | [Skills](addons/skills.md) |
| Sub-agents | [Authoring sub-agents](authoring/sub-agents.md) | [Sub-agents](addons/sub-agents.md) |
| Memory blocks | [Authoring memory blocks](authoring/memory-blocks.md) | [Memory blocks](addons/memory-blocks.md) |
| Tools | [Authoring tools](authoring/tools.md) | [Tools](addons/tools.md) |
| Slash commands | [Authoring slash commands](authoring/commands.md) | [Slash commands](addons/commands.md) |
| Prompt contexts | [Authoring prompt contexts](authoring/prompt-contexts.md) | [Prompt contexts](addons/prompt-contexts.md) |
| Templates | [Authoring templates](authoring/templates.md) | [Templates](addons/templates.md) |
| Lua scripts | [Authoring Lua scripts](authoring/lua-scripts.md) | [Lua scripts](addons/lua-scripts.md) |
| Hooks | [Authoring hooks](authoring/hooks.md) | [Hooks](addons/hooks.md) |
| Help pages | [Authoring help pages](authoring/help-pages.md) | [Help pages](addons/help-pages.md) |

## How to check an addon

After you write or change an addon file:

1. **Save the file.** dASS notices the change without a restart. If the file was written by the assistant during its work, the change is picked up when the assistant finishes its current step. If a Lua script needs the addon in the same run, call `dass.addon.reload()` once after the last write.
2. **Look at the card.** Open **Chat settings → Addons** and the page for that kind. If dASS could not read the file, the card shows a diagnostic message; an addon with a problem is not used by agents.
3. **Try it in the chat.** Use it the way it is meant to be used: `/skill:<name>` for a skill, `/agent:<name> <message>` for a sub-agent, `/tool:<name>` for a tool, or a message that should make the assistant find and load the addon.
4. **For an agent-facing check:** `addon-search` should find the addon, and `addon-info` with the addon name should show its detailed information, including manuals and diagnostics (for a tool, its argument schema; for a command, its token and arguments; and the diagnostics say when the addon is missing from the set, has a fatal diagnostic or is disabled for the agent).

`/addon-reload` is an emergency command that forces a full scan of the addon folders from disk. You normally do not need it: files and assistant-written addons are reloaded automatically.

## See also

- [Common frontmatter fields](authoring/frontmatter.md) - fields that every addon kind understands.
- [Addons](addons.md) - what addons are and how to configure them.
- [Addon packs](addons/packs.md) - where packs are kept.
- [For developers](developers.md) - the shared formats an addon file refers to, starting with the [icon reference](developers/icons.md).
