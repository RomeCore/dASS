---
order: 70
description: "Prompt contexts are the sections the system prompt of an agent is assembled from, plus scripts that add current information - git status, time, project rules - to the prompt automatically."
tags: [prompt context, prompt contexts, context/, live-tail, supersede, system prompt, section, addon]
---
# Prompt contexts

A **prompt context** is a piece of text that becomes part of the instructions sent to the model. The system prompt of an agent is assembled from several such sections, and you can add your own sections with a script.

There are two kinds of prompt contexts:

- **Built-in sections** ship with the application: the base system prompt and its components, identity (persona and specialization), skills, sub-agents, memory blocks, tools, working directories, help pages and the system-reminder explanation. Most are always present; the working-directories and help-pages sections can be switched off for an agent.
- **Scriptable contexts** are files you write. A context script runs when the prompt is built and its output becomes a small section of the prompt. This is useful for information that should be fresh on every request: the current git branch and changed files, the time, a probe of the environment, or project rules you always want the assistant to remember.

A context script is not a tool and not a command. It never appears in the addon tools list, the model cannot call it, and it cannot change the conversation. Its only job is to produce text that the prompt engine places into the request.

## Where context files live

A scriptable context is a single file in the `context/` folder of an addon pack:

- `context/<name>.<ext>` - the file name without the extension is the context name, and the name is also the XML tag the model sees.

The extension chooses the language, and the frontmatter is written inside a comment of that language:

| Extension | Language | Frontmatter |
|---|---|---|
| `.lua`, `.alua` | Lua (AsyncLua) | `--[[` ... `]]` |
| `.py` | Python | `"""` ... `"""` |
| `.sh` | Bash | `#---` ... `#---` |
| `.ps1` | PowerShell | `#---` ... `#---` |
| `.bat`, `.cmd` | Batch | `REM ---` ... `REM ---` |

Lua works in every build and is the preferred language: the body runs on AsyncLua (so `await` is available) and has the application's Lua API. Python and shell contexts need the Desktop build. A context's body runs every time the prompt is built - once per model request, which is many times during one conversation - so keep it cheap. A `git status` is fine; a network call is not.

A minimal Lua context looks like this:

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

To find out where packs and their `context/` folders are located, see [Addon packs](packs.md). For the full file format, every field and the body contract, see [Authoring prompt contexts](../authoring/prompt-contexts.md).

## How a context is used

Prompt contexts are applied automatically; you do not invoke them. The two kinds of scriptable contexts differ in where their text lands:

- **`live-tail`** - the script runs on every prompt build and its text is added to the **current request only**. Nothing is stored in the conversation. Use it for facts that are cheap to recompute and worthless once stale: time, branch, dirty files, environment probes.
- **`supersede`** - the text is remembered as a stamp on the agent's message and is shown to the model again when the old stamp is no longer visible (for example after the conversation has been compacted). A new stamp is created only when the text changes. Use it for information the assistant must not forget: project rules, a list it has to keep in mind across a long turn.

The text is wrapped into an XML tag named after the context, so the model sees:

```xml
<git-status>
## main...origin/main
 M README.md
</git-status>
```

If the name starts with a digit, an underscore is added before it: `1-report` becomes the tag `<_1-report>`. An empty or whitespace-only output means "no context this time": no section and no stamp is added.

A context script has a time limit: **2 seconds** by default, up to 10 seconds when declared. If the script runs longer than the limit, or fails with an error, dASS logs a warning and simply leaves the section out - the request is not broken.

Built-in sections use a different mechanism: they are part of the anchored system prompt and are updated as deltas announced to the model. You do not need to configure them unless you want to turn off the working-directories or help-pages section for an agent.

### Fixed and modifiable contexts

On the agent's page:

- **Fixed** contexts are always enabled and cannot be turned off. These include the base system prompt, identity, skills, sub-agents, memory blocks, tools and system-reminder sections.
- **Modifiable** contexts can be switched on or off for each agent - the working-directories section, the help-pages section and every scriptable context.

A switched-off context disappears from the system prompt. A context switched on after the prompt was frozen is announced to the agent as a change.

## Configuring prompt contexts in the interface

Open **Chat settings → Addons → Prompt contexts** to see every available context as a card. This page is a read-only catalogue: you can search and inspect cards, see the kind and variability chips, and press **Refresh** to rescan the disk. Enabling and disabling is done per agent.

To configure what a particular agent uses, open **Chat settings → <agent name> → Context** and find the **Prompt contexts** section there. In it you can:

- switch each modifiable context on or off;
- use **Enable prompt contexts by default** for contexts that have no explicit switch;
- see the fixed contexts with their switch disabled, because they are always on;
- open a context card's **Parameters** block when the context declares user settings, and edit them.

Context settings inherit from **Application → Chat profile → Agent**; the inheritance selector on the page chooses the level. If your context files are in an unusual folder, connect it in **Chat settings → Addons → Additional Sources per Type → Prompt contexts**.

## If a context does not work

A broken context file still appears in the list, but its card shows a diagnostic message and the context is not used by agents.

| Message or problem | What to do |
|---|---|
| Invalid kind / Kind is invalid | The `kind` field must be `live-tail` or `supersede`. Note that when `kind` is omitted it defaults to `supersede`, not `live-tail` - write it explicitly. |
| Name/File Mismatch | The `name` in frontmatter must equal the file name without the extension. |
| Invalid Name Format | The context name may contain only Latin letters, digits, `-` and `_`, up to 64 characters. |
| Missing YAML / Missing description | The file has no frontmatter block or no `description`; add them. |
| The context is never added to the prompt | Check that it is enabled for the current agent, that the script prints text (empty output means "no context"), and that it does not hit the timeout. A runtime error also leaves the context out and writes a warning to the log. |
| The context appears on every turn and costs tokens | A `live-tail` runs on every prompt build. Make the body cheaper, raise the timeout only if needed, and consider whether the information belongs in a `supersede` context instead. |
| A `supersede` context keeps re-announcing itself | The comparison is byte-exact. A trailing newline from `print` that changes between runs counts as a change; print the same text byte for byte. |

## If you are an agent

A prompt context is prompt content, not an action: you cannot run, inject, refresh, reorder or remove one. `addon-search` and `addon-info` show the prompt contexts of the current agent as a read-only catalogue (kind, variability, timeout for scripts), so you can tell the user which section produced a tag they see and where its text lands.

To add a context, write `context/<name>.<ext>` in an addon source: `.agents/` in the working directory, `.llmassist/packs/<pack>/` for a pack, or `%LOCALAPPDATA%\.llmassist/` for machine-wide. After writing the file, the change is picked up when your current step ends; if you need it in the same run, call `dass.addon.reload()` once from Lua after the last write. The context runs on the next prompt build. The complete file format and body contract are described in [Authoring prompt contexts](../authoring/prompt-contexts.md).

## See also

- [Addons](../addons.md) - what addons are and how to configure them.
- [Addon packs](packs.md) - where context files are found.
- [Templates](templates.md) - prompt parts that build the static part of the prompt.
- [Authoring prompt contexts](../authoring/prompt-contexts.md) - how to write a context file.
