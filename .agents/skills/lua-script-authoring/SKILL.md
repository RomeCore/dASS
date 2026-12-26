---
name: lua-script-authoring
description: Write or amend a dASS Lua script addon - the scripts/lua/<name>.lua file that loads into a chat's shared Lua state, declares its dependencies in the frontmatter and publishes a namespace (`_NS`) that tools, slash commands and `lua-execute` then call. Use when creating a new script, editing or debugging one, declaring `dependencies` / `optional-dependencies`, returning cleanup handlers for update and disable, or when a script does not load because a dependency is missing.
---

# Lua script authoring (dASS)

A `scripts/lua/` file is a **chat-level Lua library**, not a tool, not a command and not a prompt part. Its body runs **once per chat's Lua state**, before any tool or command script runs, and the only thing it can hand out is its **namespace table** (`_NS`). Everything else - a tool, a `/command` written in Lua, `lua-execute` - sees that table in `_G`, because they all execute against a shallow clone of the same globals.

Two things changed the shape of this file compared to older scripts: it **declares what it depends on**, and it **returns the handlers that undo it**. Both are described below.

The file's job is therefore narrow: **declare dependencies, publish functions under a namespace, say what they are via `manuals`, and return the cleanup.**

## Steps

### 1. Decide that a script is the right kind

| You want | The kind is |
|---|---|
| the model to call it, with a schema and a result panel | a **tool** (`tools/*.lua`) |
| the user to type `/name` | a **slash command** (`commands/*.lua`) |
| code **shared by** a tool and a command | a **script** (`scripts/lua/*.lua`) |
| prompt text injected into the system prompt | a **skill** / prompt part |

A script is never invoked directly: it is not in the toolset, the model never sees it, and no token resolves to it. Its callers are other Lua bodies.

*Done when:* the caller(s) are named - which tool and which command will call `ns.fn()`.

### 2. Fix the namespace before writing the body

The namespace is the script's public API, and the one part that fails invisibly:

- it must be **reachable as Lua code** - `git`, `gitlib`, `pack.git`. Reserved words (`local`, `end`, `function`, `nil`, ...) produce a table that exists but can never be written as `local.git`; you would need `_G["local"]["git"]`, which nobody will do.
- **do not take a root the native API already owns** (`dass`, `fs`, `json`, `process`, `time`, `web`, `regex`, `icon`, `image`, `random`, `crypto`, `os`, `datetime`, `asynclua`). Those keys are already published by the native parts and are sealed, so your first write to one of them fails the load with "already published by". Pick your own domain root.
- it should name the **domain**, not the caller (`git`, not `commitmessage`), because several callers share it.
- `namespace: ""` means "the global table" - almost always wrong for a helper, and the same seal applies there.

Two scripts may share one namespace: they contribute different keys to one table, and the load order decides who publishes first. A key published by one script can never be replaced by the other - the second write fails with the owner's name. That is deliberate: it is what stops one script from quietly shadowing another's function.

*Done when:* `namespace` is a valid Lua identifier path, non-reserved, unprefixed by `dass`, and says what the code does.

### 3. Write the file

Markers are `--[[` ... `]]`, like every Lua addon, and `name` must equal the file name (minus the extension) - a mismatch raises `NameFSMismatch` and the script may load under the wrong name.

```lua
--[[
name: gitlib
title: Git helpers
description: 'Shared git collection and rendering used by the git-full-diff tool and the commit-message command.'
namespace: git
dependencies:
  - 'rpc'
  - 'dass-chat'
  - 'ns$scriptlib'
optional-dependencies:
  - 'ns$llmcost'
manuals: |
  --- git - shared git helpers

  FUNCTIONS:

  --- async git.collect(repo) -> table
    Runs the git queries and returns { repo, branch, tracked, untracked, recent, scopes }.
    - tracked:   array of { path, add, del, binary }
    - untracked: array of { path, lines, binary, size, content }
    - recent:    array of "oneline" commit subjects
    - scopes:    array of scope strings collected from the last 500 commits

    --- git.summary_view_model(data) -> table
    Builds the dynamic view model for the diff summary panel.
]]

local function split_lines(s)
	if s == nil or s == "" then return {} end
	return regex.split("\r?\n", s)
end

local async function git(...)
    -- process.exec hands back a live handle at once; wait for it and shape the text here.
    local handle = process.exec("git", { "--no-pager", ... }, { timeout_seconds = 180 })
    if not handle then return nil end
    await handle:wait()
    return handle:stdout()
end

_NS.split_lines = split_lines

_NS.collect = async function(repo)
	-- ... only what the callers cannot do themselves
	return { repo = repo, recent = {}, scopes = {} }
end

-- Returned handlers: an update keeps the window/styles alive, a disable takes them down.
local function removeUi()
	-- drop whatever was registered here
end

return nil, removeUi
```

Rules the body has to satisfy:

- **publish through `_NS`** (`_NS.fn = ...`, `function _NS.fn()`). A top-level `local` dies with the chunk.
- **`_NS` exists only during the load.** Never read a global `_NS` later; assign it once, at the top level.
- **a bare assignment declares a local.** `x = 1` at the top level is a *local* `x`, not a global - the compiler is set to locals-by-default, and a global cannot be created at load at all. Writing to a local declared in an enclosing block or function works and is captured as an upvalue.
- **`async` works** (`await` in the body and in functions the callers await). No stdout at load: `print` has no surface, use `dass.log.*`.
- **no `require` / `package` / `dofile` / `loadfile`.** The namespace table *is* the module system; a second script simply publishes another namespace.

*Done when:* every function a caller needs is reachable as `namespace.fn` after the load.

### 4. Declare dependencies

The frontmatter says what must be loaded before this body runs:

| Entry | Means |
|---|---|
| `gitlib` | that script, by its `name` (a key, an alias or the file name all resolve) |
| `ns$git` | **every** script publishing into the namespace `git` |

Rules that actually bite:

- **A namespace entry is exact.** `ns$git` covers `git`, and does **not** cover `git.repo` - the two are separate namespaces, each with its own contributors. Depend on each one you read.
- **A missing hard dependency blocks the script, not the world.** The script is not loaded, an error names the culprit, and every script that depends on *it* is blocked too. When the missing script appears, the blocked ones load on the next reconcile.
- **A cycle is not an error.** Its members are grouped, loaded in `Order` then `name` order, and a warning names the group once per chat. `Order` matters here and almost nowhere else.
- **`optional-dependencies` never block.** An optional target is loaded first when it exists; when it does not, the body runs anyway and must handle nil (`if gitlib == nil then ... end`). Declaring one also counts as declaring it for the undeclared-read warning.
- **Declaring a dependency silences the "reads X without declaring" warning**; that warning fires only for values another *file* script published, only at load time, and only for the script whose chunk does the reading. It sees the read itself, not a later call through a captured reference - so it is a hint, not a proof.

*Done when:* every namespace and script the body touches at load is declared, and the log shows no `without declaring the dependency` line for this script.

### 5. Return the cleanup

The body's **return value** is the cleanup contract. There is no marker, no magic line: a `--$` block is just a comment now, and its code would run at load.

| The body returns | The platform calls |
|---|---|
| nothing | nothing, ever - whatever you registered stays until the chat closes |
| one function | it on both an update and a disable |
| `before_update, before_disable` | each in its own role; `nil` in a slot means "nothing for that role" |

```lua
return function(is_disable)
	if is_disable then
		-- the script is going away: drop the rpc server, the window, the schedule job
	else
		-- a new version of this script is about to load: release what would be duplicated
	end
end
```

- **`is_disable` is a forecast, not a fact.** It is `true` when the plan expects the script to be gone and `false` when a new version is about to be loaded. If a *dependency* fails later in the same pass, a script that was told `false` simply does not come back - the handlers are not called a second time.
- **Returning nothing is the leak.** A body that throws half way, or that returns nothing, leaves every handle it registered alive: `dass.rpc.listen`, `dass.ui.create_control` + `dass.chat.append_data`, `dass.schedule.*`, `dass.hook.register`, `chat.on_close`, terminals. Wrap the load in `pcall` and return a handler.
- **A handler that throws is logged and skipped**; it does not break the rest of the pass.
- The handlers run **before** the script's keys are withdrawn from the namespace, so `_NS` still resolves inside them.

*Done when:* you can state what the script registers, and which of those things the handler removes.

### 6. Give the namespace manuals

`manuals:` is attached to the namespace and read back through the registry, not through the table, by the script's name: `print(manuals("git"))`. `print(namespaces("string"))` lists the namespace paths, `print(owners("git"))` lists the scripts publishing into one, `is_available("git")` tells whether the script loaded. `dass.help()` no longer exists.

Write it in the same shape as the native namespaces: one `--- ns.fn(args)` per function, parameters, returns, then examples. This is the only documentation anyone (human or agent) can reach at runtime - a helper without manuals is a helper nobody will call twice.

*Done when:* `print(manuals("<script name>"))` prints the functions, not an error.

## Lifecycle, precisely

1. The chat-scoped `LuaService` is created **on first use** (a tool, a command or the `lua-execute` tool) - not at chat start. Until then nothing is loaded and no load line appears in the log.
2. Native API parts (`[LuaApi]` classes) load first and populate `dass.*`, `fs`, `process`, ...
3. File scripts load in **dependency order**: a dependency before its dependents, cycle members grouped by `Order` then name, blocked scripts skipped.
4. Each body runs as one chunk with `_NS` bound to its namespace table, then `_NS` is removed from globals.
5. **A change reloads the script and its dependents**, not the whole state: the changed script is unloaded, the scripts that declared a hard or optional dependency on it are unloaded too (dependents first), then all of them are loaded again in dependency order. A script that declares nothing is never reloaded because of somebody else.
6. **Moving a file is not a change.** If the content and the frontmatter are identical, the script keeps running under its new path (`moved ... no reload` in the log).
7. The state is rebuilt from a snapshot only on an explicit `/lua-reset` - the recovery path, not the reaction to a change.
8. A body that throws at load is logged and skipped - the other scripts still load, and the namespace of the failed script stays absent.

## The namespace is sealed

Every namespace table - `_G` included - is a **sealed store**: the values live behind a metatable, not in the table.

| What | How it behaves |
|---|---|
| writes during the load | only into **its own** namespace, and only new keys; writing into `dass`, `fs` or into another script's namespace is an error |
| re-writing its own key during the same load | allowed - a script may replace what it published moments ago |
| writes after the load (`lua-execute`, a tool, a UI callback) | a new key is allowed anywhere; replacing a published key is an error naming the owner |
| `rawset` / `rawget` | replaced: on a namespace they follow the same rules, on ordinary data they stay raw |
| `pairs(ns)` | the published values, nothing else |
| `#ns` | how many values are published |
| `next(ns)` | `nil` - the metatable cannot override `next`; use `pairs` |
| `ipairs(ns)` | nothing; there is no `__ipairs` in this dialect |
| the table itself | empty; the values are in the store |
| manuals, markers | out of the table, invisible to `pairs`; reach the manuals via `manuals("<script name>")` or `print_namespace_manuals(ns)` |

Consequence worth designing around: `_NS.cache = {}` is fine and `myns.cache[k] = v` still works (the *value* is ordinary data), but `myns.cache = nil` or `myns.cache = {}` again is a write to a **published key** and fails. Keep mutable state in a closure or in `store.session`, not in a re-assigned namespace key.

## What the callers get

| Caller | Its own globals | Can reach |
|---|---|---|
| tool (`tools/*.lua`) | `tool_args`, `dass.tool.current_call()` | every namespace, `dass.chat`, `dass.ui` |
| command (`commands/*.lua`) | `command_args`, `dass.command.context.get_message()` | every namespace, `dass.chat`, `dass.ui` |
| `lua-execute` | nothing extra | every namespace (tool context is ambient) |

A tool and a command run **inside** a turn, and `dass.chat` enforces it: `send`, `continue_generation`, `flush`, `stop_and_flush`, `wait_for_idle`, `regenerate`, `resend`, `edit`, `switch_branch` and `delete` take the chat operation level, which cancels the turn they would run in, so they throw from a tool or a command. Only `dass.chat.queue({ content = ... })` - a message into the follow-up queue, no execution scope at all - and `dass.chat.stop()` work there. A `dass.ui` control callback and a `dass.chat.on_close` hook are not part of a turn and get the whole surface.

A namespace function can also call a tool by name - `await dass.tool.call("git-full-diff", { path = "." })` - which is a trusted, in-memory call: no policy, no confirmation, **no UI surface** (a form or a `append_data` panel from a nested call has nowhere to render). It returns the `tool_call` handle of the call: `content` (text), `structured` and `success` are its properties.

A command (or a tool) can raise an interactive terminal with `process.run_terminal(command, [args], { cwd, env })` and attach the returned `terminal` handle with `append_data()` on any host. The handle is not attached implicitly, and the process lives exactly as long as the attachment does - removing the attachment kills it.

## Settings and visibility

Scripts are the `AddonKind.LuaScript` kind, collected per chat (`ChatScriptSettings.Scriptset`, inherited app -> chat). Each one appears as a card with source, namespace chip, manuals block and an **enabled-only** toggle - there is no `hidden` mode for scripts, because they are never injected into a prompt.

Two consequences:

- **anything a helper provides can be switched off by the user.** A caller should fail with a readable message, not `attempt to index nil (global 'git')`.
- **the state is per chat**, so N open chats = N loads of every script.

## State that outlives a reload

| Store | Survives | Dies with |
|---|---|---|
| `store.session` | a Lua script reload | the chat |
| `store.appsession` | a Lua script reload | the application |
| `store.chat` | the application restart - it lives in the chat database | the chat |
| `store.file` / `workdir` / `user` | everything, it is a JSON file | - |

A persisted store keeps a Lua **function** as bytecode: it comes back callable, its upvalues do not - a captured local reads as nil, globals (`dass.*`, another script's namespace) resolve at call time. Write such a function against its arguments and against what it reads back out of the store, not against a `local` of the chunk that created it. A value that is not Lua code - a C# callback, a userdata, a task - is still lost, with a warning that names the path.

## What bites

- **A namespace nobody can type.** `namespace: local` parses, loads, and is unreachable as `local.git`.
- **A namespace that shadows a native one.** `namespace: dass` (or `fs`, `json`, ...) fails on the first key the native part already published, with the owner's name in the message.
- **A key another script already published in a shared namespace.** Same error: the first publisher keeps it.
- **A colon in an unquoted frontmatter value.** `title: Tree test: base library` is not valid YAML - the whole frontmatter is dropped and the script never reaches Lua. Quote it: `title: 'Tree test - base library'`.
- **A `#` inside a value** starts a comment unless the value is quoted; `manuals` as a `|` block is the safe shape for multi-line text.
- **A quoted `ns$` entry is not required but is harmless**; `- ns$git` and `- 'ns$git'` are the same string.
- **A namespace dependency on your own namespace.** `namespace: git` plus `dependencies: [ns$git]` is dropped silently (it would be a self-loop), so it never blocks - and never guarantees anything either.
- **Top-level `local` as the API.** The chunk ends, the local is gone; only `_NS` survives.
- **Reading `_NS` at call time.** It is a load-time binding, removed from globals immediately after.
- **Replacing a published key to hold state.** `myns.cache = {}` a second time fails; keep the mutable table and mutate *its* keys instead.
- **`next(ns)` and `ipairs(ns)`.** Both see nothing; use `pairs`, `#`, and `print_namespace_manuals(ns)`.
- **A captured reference to a script whose dependency you did not declare.** It keeps the old function for the rest of its life: the reload only follows declared dependencies. The `without declaring the dependency` warning exists for exactly this, and only sees load-time reads.
- **Editing a script while a reload pass is running.** The pass is deferred and retried, never dropped - but it lands a moment later than the edit.
- **Expensive load-time work.** The body runs per chat, on first Lua use and on every change that touches the script or a dependency - not on every addon reload any more, but still more than once per process.
- **`print` at load.** No output surface; `dass.log` is the only visible channel.
- **A plain `[[ ... ]]` cannot hold `]]`.** It ends the string there and the remainder fails to parse; add a level (`[==[ ... ]==]`) rather than concatenating pieces - levels parse and run.
- **`return` on the same line as a call.** `print(x) return end` is a parse error in this parser; give `return` its own line, or separate the statements with `;`.
- **Reading a warning as a proof.** The undeclared-dependency warning is a load-time hint attributed to the chunk that made the read; a callback another script registered carries its own identity and is never blamed on the script that happens to be loading.

## Where to look when it misbehaves

**Before the log:** the card of the script in Chat settings -> Scripts carries its load state in this chat - `Загружен`, `Ошибка загрузки` (the exception, its type, the first frames and the time of the attempt) or `Не загружен` (which declared dependency is at fault, and whether it is missing, broken or switched off here). The counter next to the refresh button filters the list down to the scripts with a problem. The same state is in the `status:` line of the `addon-info` tool, so an agent can tell a broken script from a working one without a namespace lookup.

The Lua lifecycle is logged at `info`: `Lua state reset`, `loading: namespace=..., declared=[...]`, `loaded: ..., values=..., cleanup=...`, `changed (body, params) and will be reloaded`, `moved ... no reload`, `unloaded: disable=..., handler=..., revoked=[...]`, plus `Cyclic Lua script dependency` and `is not loaded: dependency ... is not available`. Read them with `dass.log.query({ text = "Lua script" })` or in the log viewer.

`values=` is how many keys the script itself published; `cleanup=` says which roles it handed back (`none`, `before_update only`, `before_disable only`, `before_update+before_disable`). "loaded, values=0" usually means the body wrote into a namespace that is not its own and threw, or that it published nothing.

## Neighbours

- Scriptable tools and their frontmatter: the `tool-authoring` skill.
- Slash commands and their argument schema: the `command-authoring` skill.
- User-editable script settings (`params-schema`, the card editor, `params` at load): the `addon-parameterization` skill.
- AXAML + dynamic view models (`dass.ui.create_control`, `append_data`): the `lua-ui-controls` skill.
- Live API surface: `print(namespaces("string"))`, `print(owners("dass.tool"))`, `print(print_namespace_manuals(dass.tool, fs, process))`.
