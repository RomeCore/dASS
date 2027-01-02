---
order: 180
description: "Authoring Lua script addons: scripts/lua/ file format, namespace and _NS, dependencies and optional-dependencies, manuals, cleanup handlers, AsyncLua rules, lifecycle and common mistakes."
tags: [authoring lua script, lua script file, scripts/lua, _NS, namespace, dependencies, optional-dependencies, manuals, cleanup, asyncLua]
---
# Authoring Lua scripts

This page is the complete contract for a Lua script addon file (`scripts/lua/`). For what a Lua script is and how it is used and configured, see [Lua scripts](../addons/lua-scripts.md). Common fields such as `title`, `category`, `tags`, `icon`, `order`, `aliases` and `enabled` are described in [Common frontmatter fields](frontmatter.md).

A Lua script is a **chat-level Lua library**: its body runs once per chat's Lua environment, before any tool or command body runs, and it publishes a **namespace table** (`_NS`) that tools, commands, prompt contexts, hooks and `lua-execute` can reach.

## File and name

A Lua script is a single file in `scripts/lua/<name>.lua` (or `.alua`) inside an addon pack. The file name without the extension is the script name, and the `name` field in frontmatter must equal it. The frontmatter uses `--[[` ... `]]`:

```lua
--[[
name: gitlib
title: Git helpers
description: Shared git collection and rendering used by the git tool and the commit-message command.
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

  --- git.summary_view_model(data) -> table
    Builds the dynamic view model for the summary panel.
--]]

local function split_lines(text)
	if text == nil or text == "" then return {} end
	return regex.split("\r?\n", text)
end

_NS.split_lines = split_lines
_NS.collect = async function(repo)
	return { repo = repo, recent = {}, scopes = {} }
end

local function removeUi()
	-- release whatever this script registered
end

return nil, removeUi
```

## Fields

| Field | What it means |
|---|---|
| `name` | The script name; must equal the file name without the extension. A mismatch raises a diagnostic and the script may load under the wrong name. |
| `description` | Shown to the user and used by addon search. Required for scriptable/addon files. |
| `namespace` | The namespace name this script publishes into. `""` means the global table. When omitted, no namespace is used and `_NS` is nil. |
| `dependencies` | Hard dependencies: script names and `ns$<namespace>` entries that must load before this script. |
| `optional-dependencies` | Soft dependencies: loaded first when present, never block the script when missing. |
| `manuals` | Documentation text attached to the namespace and read back through `manuals("<script name>")`, `print_namespace_manuals(namespace)` and `addon-info`. |
| `params-schema` | User-editable parameters for the card; read at load as `params`. See [Common frontmatter fields](frontmatter.md). |
| `metadata.version` | Optional script version (a semantic version such as `1.2.0`), declared as `metadata: { version: '1.2.0' }`. It is matched by dependency version restrictions; a script without a version does not satisfy a restricted dependency. |

## Namespace rules

The namespace is the script's public API, and it fails invisibly when chosen badly:

- **It must be reachable as Lua code.** `git`, `gitlib`, `pack.git` are fine. A reserved word (`local`, `end`, `function`, `nil`, ...) produces a table that exists but can never be written as `local.git`; you would need `_G["local"]["git"]`.
- **Do not take a root the native API already owns**: `dass`, `fs`, `json`, `process`, `time`, `web`, `regex`, `icon`, `image`, `random`, `crypto`, `os`, `datetime`, `asynclua`. Those namespaces are already published and sealed; the first write fails the load.
- **Name the domain, not the caller** (`git`, not `commitmessage`), because several callers share it.
- **`namespace: ""` means the global table** - almost always wrong for a helper, and the same seal applies.
- Two scripts may share one namespace when they contribute different keys; the load order decides who publishes first. A key published by one script can never be replaced by another - the second write fails with the owner's name.

## Body rules

- **Publish through `_NS`** (`_NS.fn = ...`, `function _NS.fn(...) ... end`). A top-level `local` dies when the chunk ends.
- **`_NS` exists only during the load.** It is bound to the namespace table before the body runs and removed from globals right after. Never read a global `_NS` later; assign once at the top level.
- **A bare assignment declares a local.** `x = 1` at the top level is a *local* `x`, not a global - the compiler is set to locals-by-default, and a global cannot be created at load at all. Writing to a local declared in an enclosing block or function works and is captured as an upvalue.
- **`async` works**: the engine is AsyncLua, so `await` works in the body and in functions callers await.
- **No stdout at load**: `print` has no surface during load. Use `dass.log.*` for diagnostics.
- **No `require`, `package`, `dofile`, `loadfile`.** The namespace table is the module system; a second script publishes another namespace.

## Dependencies

The frontmatter says what must be loaded before this body runs:

| Entry | Means |
|---|---|
| `gitlib` | That script, by its `name` (a key, an alias or the file name all resolve). |
| `gitlib >=1.2.0` | That script, but only when its version satisfies the restriction. |
| `ns$git` | **Every** script publishing into the namespace `git`. |
| `ns$git ^=1.0.0` | Scripts publishing into the namespace `git` whose version satisfies the restriction. |

Rules that bite:

- **A namespace entry is exact.** `ns$git` covers `git`, and does **not** cover `git.repo` - those are separate namespaces with separate contributors. Depend on each namespace you read.
- **A missing hard dependency blocks the script, not the world.** The script is not loaded, a diagnostic names the culprit, and every script depending on *it* is blocked too. When the missing script appears, the blocked ones load on the next reconcile.
- **A cycle is not an error.** Its members are grouped, loaded in `order` then `name` order, and a warning names the group once per chat. `order` matters here and almost nowhere else.
- **`optional-dependencies` never block.** An optional target is loaded first when it exists; when it does not, the body runs anyway and must handle nil (`if gitlib == nil then ... end`). Declaring one also counts as declaring it for the undeclared-read warning.
- **Declaring a dependency silences the "reads X without declaring" warning.** The warning fires only for values another file script published, only at load time, and only for the script whose chunk does the reading. It sees the load-time read, not a later call through a captured reference - so it is a hint, not a proof.

## Versions and version restrictions

A Lua script can declare its own version in the metadata mapping:

```lua
--[[
name: gitlib
metadata:
  version: '1.2.0'
--]]
```

A dependency entry may carry version restrictions after the name (for a script or for a `ns$namespace` entry):

| Expression | Means |
|---|---|
| `>=1.2.0`, `>1.2.0`, `<=2.0.0`, `<2.0.0`, `==1.2.0`, `!=1.2.0` | Semantic version comparison against the declared version. |
| `^=1.2.0` | Same major version and at least the target (`>=1.2.0` within major 1). |
| `~=1.2.0` | Same major and minor version and at least the target. |
| `===1.2-beta` | Exact string equality, for versions that are not valid semantic versions. |

Combine conditions with `&` or `,` (all must match) and alternatives with `|` (any may match), for example `ns$git >=1.2.0 & <2.0.0` or `gitlib ==1.2.0 | ==1.3.0`. Whitespace between tokens is optional.

- A restriction filters the matching scripts to those whose declared version is allowed. If a script exists but no matching version satisfies the restriction, the dependent is blocked with reason **has an incompatible version**.
- A script that declares no version never satisfies a restricted dependency; an unrestricted dependency matches it as usual.
- Native Lua API namespaces also have versions, so a script can restrict a native dependency as well.
- The version is shown in the card's metadata block.

## Cleanup contract

The body's **return value** is the cleanup contract. There is no marker or magic line; a comment block does not register a handler.

| The body returns | What the platform calls |
|---|---|
| nothing | nothing, ever - whatever was registered stays until the chat closes |
| one function | it on both an update and a disable |
| `before_update, before_disable` | each in its own role; `nil` in a slot means "nothing for that role" |

```lua
return function(is_disable)
	if is_disable then
		-- the script is going away: drop the rpc server, window, schedule job
	else
		-- a new version of this script is about to load: release what would be duplicated
	end
end
```

- **`is_disable` is a forecast, not a fact.** It is `true` when the plan expects the script to be gone and `false` when a new version is about to load. If a dependency fails later in the same pass, a script told `false` simply does not come back - the handler is not called a second time.
- **Returning nothing is the leak.** A body that throws halfway or returns nothing leaves every handle it registered alive: `dass.rpc.listen`, `dass.ui.create_control` + `dass.chat.append_data`, `dass.schedule.*`, `dass.hook.register`, `chat.on_close`, terminals. Wrap the load in `pcall` and return a handler.
- **A handler that throws is logged and skipped**; it does not break the rest of the pass.
- The handlers run **before** the script's keys are withdrawn from the namespace, so `_NS` still resolves inside them.

## Manuals

`manuals:` is attached to the namespace and read back through the registry by the script's name: `print(manuals("git"))`. `print(namespaces("string"))` lists the namespace paths and `print(owners("git"))` lists the scripts publishing into one. Write it in the same shape as the native namespaces: one `--- ns.fn(args)` per function, parameters, returns, then examples. This is the only documentation a user or agent can reach at runtime.

## Lifecycle and reloading

1. The chat-scoped Lua environment is created **on chat load/start**, so scripts can be used to create custom UI and register tasks in the scheduler. Combine it with **pinned chats** (chats that load automatically on application startup).
2. Native API parts load first and populate `dass.*`, `fs`, `process`, and so on. All native parts are **independent** and can be turned off in settings.
3. File scripts load in **dependency order**: dependencies before dependents; cycle members grouped by `order` then `name`; blocked scripts skipped.
4. Each body runs as one chunk with `_NS` bound to its namespace table, then `_NS` is removed from globals.
5. **A change reloads the script and its dependents**, not the whole state: the changed script is unloaded, the scripts that declared a hard or optional dependency on it are unloaded too (dependents first), then all of them load again in dependency order. A script that declares nothing is never reloaded because of somebody else.
6. **Moving a file is not a change.** If content and frontmatter are identical, the script keeps running under its new path.
7. The state is rebuilt from a snapshot only on an explicit `/lua-reset` - the recovery path.
8. A body that throws at load is logged and skipped; other scripts still load, and the failed script's namespace stays absent.

## Sealed namespaces

Every namespace table - `_G` included - is a **sealed store**: the values live behind a metatable, not in the table.

| What | How it behaves |
|---|---|
| Writes during load | Only into **its own** namespace, and only new keys; writing into `dass`, `fs` or another script's namespace is an error. |
| Re-writing its own key during the same load | Allowed - a script may replace what it published moments ago. |
| Writes after load (`lua-execute`, a tool, a UI callback) | A new key is allowed anywhere; replacing a published key is an error naming the owner. |
| `rawset` / `rawget` | Follow the same rules on a namespace; stay raw on ordinary data. |
| `pairs(ns)` | The published values, nothing else. |
| `#ns` | How many values are published. |
| `next(ns)` | `nil` - a metatable cannot override `next`; use `pairs`. |
| `ipairs(ns)` | Nothing; there is no `__ipairs` in this dialect. |

A consequence worth designing around: `_NS.cache = {}` is fine and `myns.cache[k] = v` still works (the *value* is ordinary data), but `myns.cache = nil` or re-assigning `myns.cache` fails - it is a write to a published key. Keep mutable state in a closure or in `store.session`, not in a re-assigned namespace key.

## Callers and settings

| Caller | Its own globals | Can reach |
|---|---|---|
| tool (`tools/*.lua`) | `tool_args`, `dass.tool.current_call()` | every namespace, `dass.chat`, `dass.ui` |
| command (`commands/*.lua`) | `command_args`, `dass.command.context.get_message()` | every namespace, `dass.chat`, `dass.ui` |
| `lua-execute` | nothing extra | every namespace |
| prompt context / hook | its own payload globals | every namespace, the Lua API |

A tool and a command run inside a turn; `dass.chat` enforces it: calls that start or rewrite a turn (`send`, `regenerate`, `edit`, `switch_branch`, `delete`, and similar) throw from a tool or a command. Only `dass.chat.queue(...)` and `dass.chat.stop()` work there. A `dass.ui` control callback and a `dass.chat.on_close` hook are outside a turn and get the whole surface.

A namespace function can call a tool by name - `await dass.tool.call("git-full-diff", { path = "." })` - a trusted in-memory call: no policy, no confirmation, no UI surface. It returns the `tool_call` handle of the call: `content`, `structured` and `success` are its properties.

Scripts are collected per chat (`scripts/lua/` addons). Each appears as a card with source, namespace chip, manuals block and an **enabled-only** toggle - there is no hidden mode because scripts are never injected into a prompt. Anything a helper provides can be switched off by the user; a caller should fail with a readable message, not an index error. The state is per chat, so N open chats = N loads of every script.

## State that outlives a reload

| Store | Survives | Dies with |
|---|---|---|
| `store.session` | a Lua script reload | the chat |
| `store.appsession` | a Lua script reload | the application |
| `store.chat` | the application restart - it lives in the chat database | the chat |
| `store.file` / `workdir` / `user` | everything, it is a JSON file | - |

A persisted store keeps a Lua **function** as bytecode: it comes back callable, its upvalues do not - a captured local reads as nil, globals resolve at call time. Write such a function against its arguments and the values it reads back out of the store, not against a `local` of the chunk that created it. A non-Lua value - a callback, a userdata, a task - is lost with a warning that names the path.

## Checking and common mistakes

After editing the file, save it. The change is picked up without a restart (or at the end of the assistant's current step if the assistant wrote the file; `dass.addon.reload()` picks it up immediately inside the same run). Open **Chat settings → Addons → Lua scripts** and look at the card:

- **Loaded** - the script loaded and published its namespace;
- **Not loaded yet** - the chat's Lua environment has not been created yet;
- **Failed to load** - the body threw or the file did not parse; the card's status block shows the error, its type, the first frames and the attempt time;
- **Blocked** - a declared dependency is missing, broken or switched off here; the status block names it and the chain.

The problems counter next to the refresh button filters the list to scripts with a problem. The same state is in the `status:` line of `addon-info`.

For a diagnostic view of a written addon, call `addon-info` with the addon name: it says explicitly when the addon is absent from the addon set (a disabled pack or a file outside the scanned folders), when it has a fatal diagnostic, and when it is disabled for the agent - and it shows the addon's diagnostics, fatal or not.

Common mistakes:

- **A namespace nobody can type.** `namespace: local` parses, loads, and is unreachable as `local.git`.
- **A namespace that shadows a native one.** `namespace: dass` (or `fs`, `json`, ...) fails on the first key the native part already published, naming the owner.
- **A key another script already published in a shared namespace.** Same error: the first publisher keeps it.
- **A colon in an unquoted frontmatter value.** `title: Tree test: base library` is invalid YAML and the whole frontmatter is dropped; quote it or reword it.
- **A `#` inside a value** starts a comment unless the value is quoted; `manuals` as a `|` block is the safe shape for multi-line text.
- **A namespace dependency on your own namespace.** `namespace: git` plus `dependencies: [ns$git]` is dropped silently (it would be a self-loop), so it never blocks - and never guarantees anything either.
- **Top-level `local` as the API.** The chunk ends, the local is gone; only `_NS` survives.
- **Reading `_NS` at call time.** It is a load-time binding, removed from globals immediately after.
- **Replacing a published key to hold state.** `myns.cache = {}` a second time fails; keep the mutable table and mutate its keys instead.
- **`next(ns)` and `ipairs(ns)`.** Both see nothing; use `pairs`, `#` and `print_namespace_manuals(ns)`.
- **A captured reference to a script whose dependency you did not declare.** It keeps the old function for its whole life because the reload only follows declared dependencies.
- **A dependency restriction with no version declared.** A script without `metadata.version` does not satisfy a dependency such as `gitlib >=1.0.0`; declare the version or drop the restriction.
- **Expensive load-time work.** The body runs per chat, on first Lua use and on every change that touches the script or a dependency.
- **`print` at load.** No output surface; `dass.log` is the only visible channel.
- **A plain `[[ ... ]]` cannot hold `]]`.** Add a level (`[==[ ... ]==]`) instead of concatenating pieces.
- **`return` on the same line as a call.** `print(x) return end` is a parse error; give `return` its own line or separate statements with `;`.

## See also

- [Lua scripts](../addons/lua-scripts.md) - what a Lua script is and how to use and configure it.
- [Common frontmatter fields](frontmatter.md) - fields shared by all addons, including `params-schema`.
- [Authoring tools](tools.md) - tools that call script namespaces.
- [Authoring slash commands](commands.md) - commands that call script namespaces.
- [Authoring hooks](hooks.md) - hooks that run in the chat's Lua state.
- [Authoring addons](../authoring.md) - where addon files go and how to check them.
