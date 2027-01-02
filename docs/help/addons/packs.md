---
order: 20
description: "Addon packs are the folders where dASS looks for addons. This page explains where packs are found, what pack.json contains, how to add your own pack folders and how to enable, disable and reload packs."
tags: [addon pack, addon packs, pack, packs, pack.json, search folders, working directory, addon source]
---
# Addon packs

An **addon pack** is a folder from which dASS loads addons. Inside a pack, each kind of addon has its own subfolder: `skills/` for skills, `agents/` for sub-agents, `tools/` for tools, and so on.

You do not have to create packs by hand to use the application. dASS already looks in several standard places, so you can do any of the following:

- keep addons inside your project folder, for example in `.agents/`, so that everyone who opens the project gets the same skills and tools;
- keep your personal addons in your user profile folder, for example in `~/.agents/`, so that they are available in all your projects;
- keep addons for the whole machine in the application data folder, `%LOCALAPPDATA%\.llmassist\`;
- connect any folder you like as an addon pack in the settings.

## What a pack contains

A pack is organized by kind folders. The name of the folder decides what kind of addon a file is. For scriptable addons (tools, commands, prompt contexts and hooks), the file extension decides the language. See [Addons](../addons.md) for the complete list of kind folders.

A pack can also contain an optional `pack.json` file with a display name, description and other information:

```json
{
  "name": "My Pack",
  "description": "Personal skills and tools.",
  "icon": "Puzzle",
  "version": "1.0.0",
  "author": "Me",
  "license": "MIT",
  "compatibility": "dASS",
  "tags": ["personal", "productivity"]
}
```

- `name` and `description` are shown in the list of packs. If there is no `pack.json` file, the folder name is used as the pack name.
- `icon` is the icon shown next to the pack name in the list of packs and on the pack group card in an addon list. The value is an icon name from Material Icons, for example `Puzzle` or `Wrench`. Without it the pack shows the generic pack icon. The value form and the icon packs are described in [Icons](../developers/icons.md).
- `author`, `version`, `compatibility` and `license` are shown as pack information.
- `tags` are shown on the pack and can be used to search for it.
- If the file exists but cannot be read, the pack is marked **Invalid manifest** in the list and the folder name is used instead of the name from the file.

## Where dASS looks for addons

dASS looks for addon folders in several standard places. For each place it checks the same set of folder names. The default folder names are:

`.llmassist`, `.agents`, `.claude`, `.gemini`, `.github`, `.codex`, `.cursor`, `.openclaw`, `.windsurf`, `.roocode`, `.cline`, `.opencode`, `.lmstudio`, `.junie`, `.everywhere`.

Some of these names belong to other AI tools. That is intentional: if you already have skills or agents for another tool in `.claude/` or `.gemini/`, dASS can use them too. Because of this, the pack list may contain addons you did not create yourself.

The list of folder names that are currently searched is shown in **Chat settings → Addons → Search Folders**. In **Additional Search Folders** you can add more folder names; that setting applies to all chats, not only to the current one.

Each place where dASS looks becomes an entry in the pack list. The list shows where the pack came from using these names:

| Source shown in the list | Where the folder is | What is inside |
|---|---|---|
| `%LOCALAPPDATA%` (Application data) | `%LOCALAPPDATA%\.llmassist` | Kind folders directly inside, for example `%LOCALAPPDATA%\.llmassist\skills\`. |
| User Agents Home | A search folder in your user profile, for example `~/.agents` | Kind folders directly inside, for example `~/.agents/skills/`. |
| Workspace Agents Home | A search folder in a working directory, for example `<project>/.agents` | Kind folders directly inside, for example `<project>/.agents/skills/`. |
| Working Directory | The working directory itself | Kind folders directly in the working directory, when **Use working directories as packs** is turned on. |
| Configuration | A folder you added in **Additional Pack Paths** | Kind folders directly inside that folder. |
| Scanned | A pack folder inside a `packs/` folder of one of the places above, for example `~/.agents/packs/my-pack` or `<project>/.agents/packs/my-pack`, and every folder in `%LOCALAPPDATA%\.llmassist\packs` | Kind folders directly inside the pack folder. |

For example, if you put a file at `<project>/.agents/skills/release-notes/SKILL.md`, dASS finds it through the Workspace Agents Home pack of that project. If you put the same file at `~/.agents/packs/my-pack/skills/release-notes/SKILL.md`, it is found as a Scanned pack called `my-pack` in your user profile and is available in every project.

In **Chat settings → Addons → Working Directories** there are two switches that change which project folders are used:

- **Fetch addons from all working directories** - when turned on, dASS loads addons from every enabled working directory. When turned off, only the current working directory is used.
- **Use working directories as packs** - when turned on, each working directory itself is treated as an addon pack, so you can put `skills/`, `agents/` and other kind folders directly in the root of your project without the `.agents/` folder.

In **Chat settings → Addons → Additional Sources per Type** you can add extra folders or individual files for one specific kind of addon. For example, you can point the Skills page at an existing `skills/` folder in another location, or add a single `SKILL.md` file, without creating a whole addon pack.

## Turning packs on and off

Not every entry in the pack list can be turned off:

- The `%LOCALAPPDATA%\.llmassist` folder and the user-profile agents homes are fixed. They are always used and are shown in the list only for information.
- All other packs - project folders, scanned packs and packs added by path - can be turned on or off for the current chat profile.

Open **Chat settings → Addons → Addon Packs** to manage them. The list has a search box and filters: **All**, **Configurable** and one filter for each source. Each configurable pack has an **Enabled** or **Disabled** switch.

The **Enable packs by default** switch sets what happens to a pack that you have not changed yourself. When it is on, such packs are enabled; when it is off, all packs without an explicit switch are disabled. This is useful when you want to keep only a few packs and turn off everything else.

The settings for working directories, additional pack paths, additional sources and packs are inherited from the application to the chat profile. Use the inheritance selector on the page to choose at which level the value is set.

## Reloading packs

When you change a file in an already known pack, dASS picks up the change without restarting the application; when the assistant writes a file during its work, the change is picked up when the assistant finishes the current step.

If you create a new pack folder, move a pack to another place or add a pack path in the settings, the new pack may not appear in the list immediately. Press **Refresh** in the pack list to scan the folders again. `/addon-reload` also rescans all addon folders, but it is an emergency command for when automatic reloading is not enough.

## If you are an agent

Put a project-local pack in `.agents/packs/<pack>/` inside the working directory, or put addons for the current project directly in `.agents/<kind>/`. Addons for the whole machine go to `%LOCALAPPDATA%\.llmassist\<kind>/` or `%LOCALAPPDATA%\.llmassist\packs\<pack>\`.

After you write files, the changes are picked up when your current step ends; if you need them in the same run, call `dass.addon.reload()` once from Lua after the last write. If you created a new pack folder that is not in the pack list yet, the user may also need to press **Refresh** in the pack list.

## See also

- [Addons](../addons.md) - what addons are and how to configure them.
- [Skills](skills.md) - reusable procedures for the assistant.
- [Sub-agents](sub-agents.md) - predefined specialist agents.
- [Tools](tools.md) - scriptable tools the model can call.
- [Slash commands](commands.md) - commands you type in the chat.
