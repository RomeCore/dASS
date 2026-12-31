---
order: 90
description: "Lua scripts are shared AsyncLua libraries loaded once per chat: they publish a namespace that tools, commands and lua-execute use, and can declare dependencies, manuals and cleanup handlers."
tags: [lua script, lua scripts, scripts/lua, namespace, dependency, asyncLua, manuals, addon]
---
# Lua scripts

A **Lua script** is a helper library for the Lua code that runs in a chat. It is not a tool and not a command: the model cannot call it and no slash command invokes it. Other Lua addons - tools, slash commands, prompt contexts, hooks - and the `lua-execute` tool call functions from a script's **namespace**.

A script is the right kind when the same Lua logic is needed by more than one addon. For example, a `gitlib` script can collect git status and format it for both a tool and a slash command, so neither has to duplicate the code.

dASS uses **AsyncLua** as its Lua engine - an extended Lua with `async`/`await` support. When this help says "Lua" about scripts and scriptable addons, it means AsyncLua.

## Where script files live

A Lua script is a single file in the `scripts/lua/` folder of an addon pack:

- `scripts/lua/<name>.lua` (or `.alua`) - the file name without the extension is the script name, and the `name` field in frontmatter must equal it.

The frontmatter is written inside a Lua comment:

```lua
--[[
name: gitlib
title: Git helpers
description: Shared git collection and rendering used by the git tools and commands.
namespace: git
manuals: |
  --- git.collect(repo) -> table
  Collects branches, changed files and recent commits.
--]]

_NS.split_lines = function(text)
	if text == nil or text == "" then return {} end
	return regex.split("\r?\n", text)
end
```

The block between `--[[` and `]]` is the frontmatter: the settings that describe the script, its namespace, its dependencies and its manuals. The code after it runs once when the chat's Lua environment loads the script. The script publishes functions through the special table `_NS`; callers then use them through the namespace name, for example `git.collect(...)`.

To find out where packs and their `scripts/lua/` folders are located, see [Addon packs](packs.md). For the complete file format, namespace rules, dependencies and cleanup contract, see [Authoring Lua scripts](../authoring/lua-scripts.md).

## How a Lua script works

- **One load per chat.** A chat has its own Lua environment. It is created the first time something in that chat needs Lua (a Lua tool, a command, a hook or `lua-execute`), and each script is loaded once into it. Closing the chat discards that environment; opening another chat loads the scripts again. A script that was never loaded shows the status **Not loaded yet**.
- **Namespaces.** A script publishes its functions into a table under the name given in `namespace`. Any Lua code in the chat can reach that table: a tool calls `git.collect()`, a command does the same, and `lua-execute` can call it too. Several scripts may publish into the same namespace if they contribute different keys; a key that already exists cannot be replaced, which keeps one script from silently shadowing another's function.
- **Manuals.** The `manuals` field describes the functions of the namespace in plain text. It is shown on the card, in `addon-info`, and through the runtime `manuals("<script name>")` function, so a user or an agent can read how to call the script without opening its source.
- **Dependencies.** A script can declare what must be loaded before it: another script by name, or a whole namespace. If a required dependency is missing, the script is not loaded and the card explains which dependency failed. Scripts that depend on the blocked script are blocked too, and all of them load as soon as the missing script appears. Optional dependencies never block: the script loads anyway and must handle the missing value itself.
- **Versions.** A script can declare a version (`metadata: version`), and a dependency can require a version or a range of versions (for example `gitlib >=1.2.0`, `ns$git ^=1.0.0`). When the installed version does not match, the dependent script is blocked with the reason **has an incompatible version**. The version is shown in the script card's metadata block.
- **Reloading.** When a script file changes, only that script and the scripts that depend on it are reloaded - not the whole chat. Moving a script file without changing it keeps it running. A change in a dependency reloads the dependents, so keep the dependency list accurate.
- **Cleanup.** A script that registers things (a UI control, a schedule, an RPC listener, a hook) can return a cleanup function. dASS calls it before the script is unloaded on an update or a disable, so the script can remove what it registered. Without it, those registrations stay until the chat is closed.
- **State.** A script's state lives in the chat's Lua environment and disappears when the chat closes. Scripts that need to remember something across reloads can use the persistent stores provided by the Lua API.

Changes to scripts are picked up automatically like other addon files. `/lua-reset` resets the chat's AsyncLua environment and loads every enabled script again - it is the recovery command when a script has broken the shared Lua environment.

## Configuring Lua scripts in the interface

Open **Chat settings → Addons → Lua scripts**. On this page you can:

- search scripts by name, description or tags and group them;
- see each script's namespace chip, **Native** chip for built-in API hosts, dependency list, manuals and live load status;
- see the parameters editor when the script declares user settings;
- switch an individual script on or off;
- use **Enable unchanged scripts by default** for scripts without an explicit override;
- use the problems counter next to **Refresh** to show only scripts that failed to load or are blocked;
- press **Refresh** to rescan the disk.

Lua scripts have no **Visibility** setting: they are never inserted into the prompt and are never announced to the model, so a script is simply on or off. A switched-off script is not loaded into the chat's Lua environment and its namespace is unavailable. Built-in scripts that back the native Lua API are marked **Native**; those that are fixed cannot be turned off.

The script settings inherit from **Application → Chat profile** with an inheritance selector. If your scripts live in an unusual folder, connect it in **Chat settings → Addons → Additional Sources per Type → Lua scripts**.

## If a script does not work

The card reports the script's state in the current chat:

| Status | What it means | What to do |
|---|---|---|
| **Loaded** | The script loaded and published its namespace. | Nothing. |
| **Not loaded yet** | The chat's Lua environment has not been created yet. | Send a message that uses Lua, or run a Lua tool/command once. |
| **Failed to load** | The script body threw an error while loading, or its file could not be parsed. | Open the card's status block to read the error and the stack; fix the body or the frontmatter. |
| **Not loaded / Blocked** | A declared dependency is missing, failed to load, is switched off in this chat, or its version does not satisfy the declared restriction. | Enable or fix the named dependency; the status block names it, its version reason and any chain of dependents. |

Other common problems:

- **A caller says the namespace is nil.** The script is switched off in this chat, failed to load, or the caller uses the wrong namespace name.
- **A function from another script is stale after an update.** The caller reads a script it did not declare as a dependency; add the dependency so the caller reloads with it.
- **Two scripts want the same key in a shared namespace.** The first publisher keeps it; give the second script a different function name or its own namespace.
- **`name` does not match the file name.** The card shows a diagnostic; the script can load under the wrong name and be hard to find.
- **A namespace name is a reserved word or a native API name** (`dass`, `fs`, `json`, `process`, and similar). The script fails to load when it tries to publish into a namespace that already belongs to the application. Pick your own domain name.

Log lines about the Lua lifecycle are written at info level and can be viewed in the log viewer; the card status is the first place to look.

## If you are an agent

To add a script, write `scripts/lua/<name>.lua` in an addon source (`.agents/` in the working directory, `.llmassist/packs/<pack>/`, or `%LOCALAPPDATA%\.llmassist/`). It must publish its functions through `_NS`, declare its dependencies and provide `manuals`. After writing the file, the change is picked up when your current tool batch finishes; if you need the script in the same run (for example, if `lua-execute` writes an addon file and immediately uses it in the same code chunk), call `dass.addon.reload()` once from Lua after the last file write; in other situations it is *useless* - dASS automatically reloads addons when the tools that may touch them finish. `addon-search` and `addon-info` show the script's name, namespace, manuals and live load status, so you can check whether a script is available before calling it from Lua. The complete file format, namespace and dependency rules are described in [Authoring Lua scripts](../authoring/lua-scripts.md).

## See also

- [Addons](../addons.md) - what addons are and how to configure them.
- [Addon packs](packs.md) - where script files are found.
- [Tools](tools.md) - Lua tools call script namespaces.
- [Slash commands](commands.md) - Lua commands call script namespaces.
- [Authoring Lua scripts](../authoring/lua-scripts.md) - how to write a Lua script file.
