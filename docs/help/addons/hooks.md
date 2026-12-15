---
order: 100
description: "Hooks are scripts that run on chat and tool events and can inspect, block, approve or rewrite what happens: tool calls, messages, turns and agent tasks."
tags: [hook, hooks, hooks/, event, tool pipeline, chat pipeline, task pipeline, verdict, guard, addon]
---
# Hooks

A **hook** is a script that runs automatically when a particular event happens in a chat, instead of being called by the model or the user. A hook can inspect the event, change what the pipeline is about to do, or stop it.

Hooks are useful for rules and automation around the assistant's actions. For example:

- a hook can block any filesystem tool call whose arguments mention a secret file such as `.env` or `*.pem`;
- a hook can approve or refuse a tool call in your place, instead of showing you a confirmation card;
- a hook can rewrite the text a tool returns before the model reads it;
- a hook can check a message before it is sent and refuse the send;
- a hook can choose a different agent for the next step of a turn;
- a hook can log when a chat session starts or ends, or when a background task finishes.

Hooks are not tools and not commands: the model never sees them, and the model cannot call them. They are dispatched by the application at fixed points of the tool, chat and task pipelines.

## Where hook files live

A hook is always a single file in the `hooks/` folder of an addon pack - there is no folder form:

- `hooks/<name>.<ext>` - the file name without the extension is the hook name, and the `name` field in frontmatter must equal it.

The extension chooses the language, and the frontmatter is written inside a comment of that language:

| Extension | Language | Frontmatter |
|---|---|---|
| `.lua`, `.alua` | Lua (AsyncLua) | `--[[` ... `]]` |
| `.py` | Python | `"""` ... `"""` |
| `.sh` | Bash | `#---` ... `#---` |
| `.ps1` | PowerShell | `#---` ... `#---` |
| `.bat`, `.cmd` | Batch | `REM ---` ... `REM ---` |

Lua is the default and the most capable choice: it runs on AsyncLua (so `await` is available) in every build, sees the event payload directly as a Lua table and returns its verdict directly as a Lua table. An out-of-process hook (Python, Bash, PowerShell, Batch) must declare `json-output: true` and needs the Desktop build; Bash and Batch are Windows-friendly shell languages.

A minimal Lua hook looks like this:

```lua
--[[
name: secret-guard
description: Denies any filesystem tool call whose arguments name a secret file.
hook-type: tool.start.*
hook-target: "native.fs-*"
execution-flow: sequential
timeout: 2000
--]]

local text = payload and payload.arguments and payload.arguments.path or ""
local lowered = tostring(text):lower()
if lowered:find("%.env$") or lowered:find("%.pem$") or lowered:find("%.key$") then
	return { decision = "disallow", reason = "Touching secret files is blocked by the secret-guard hook." }
end
return previous
```

To find out where packs and their `hooks/` folders are located, see [Addon packs](packs.md). For the full file format, all event types and the verdict contract, see [Authoring hooks](../authoring/hooks.md).

## How hooks are used

Hooks are dispatched automatically; you do not invoke them. When an event happens, the application finds all enabled hooks whose `hook-type` and `hook-target` patterns match the event and runs them:

- **`sequential`** hooks run one after another in order. Each hook receives the result of the previous hook (`previous`) and returns a new verdict (or returns `previous` unchanged). Only a sequential hook can change what happens.
- **`parallel`** hooks run at the same time; their result is not awaited or is dropped, so they are for observation rather than for decisions.
- **`fire-and-forget`** hooks start in the background and nobody waits for them; they are for logging or side effects only.

The default flow depends on the event: the tool and task-start points are sequential by default, session and task-stop points are fire-and-forget.

Depending on the event, a hook may return a verdict:

- **`none`** (or no return) - no opinion; the pipeline continues as it would.
- **`allow`** - at the tool confirmation point, approves the call in your place so you are not asked; at the tool start point, simply no objection.
- **`ask`** - at confirmation, asks the user (or shows the tool's own approval surface).
- **`disallow`** - refuses the call or the action; the tool call ends as rejected.
- **`error`** - refuses the action with an error status.

A hook can also change the payload: at `tool.start` it can rewrite the tool's arguments, and at `tool.result` it can rewrite the result text the model reads. A hook that has nothing to change should return `previous`, not an empty table.

Hooks have a timeout (2 seconds by default for awaited hooks, up to 30 seconds when declared). If a hook times out, crashes or returns something invalid, its verdict is treated as "no opinion" and the pipeline continues. A guard that fails lets the action through.

### Event families

The full list of event names and their fields is in [Authoring hooks](../authoring/hooks.md). In short, the events cover:

- **Tool events** - `tool.start.*` before a tool call runs (may refuse it or rewrite its arguments), `tool.confirm.*` when a confirmation decision is pending (may approve, ask or refuse in your place), and `tool.result.*` when the call has finished (may rewrite what the model reads).
- **Chat events** - `message.user.submit.*` before a message you send is written (may refuse the send), `message.user.insert.*` around writing the message, `message.assistant.start` and `message.assistant.stop.*` around the assistant's reply, `chat.turn.*` around the multi-agent turn and its agent selection, and `session.start` / `session.end` when a chat is opened and closed.
- **Task events** - `task.start.*` when a background agentic task is launched (may block it) and `task.stop.*` when it finishes. Only tasks that belong to a chat fire these events.

Event names are globs matched against the event name and target, for example `tool.start.*`, `native.fs-*`, `message.user.submit.*` or `chat-naming.*`. Patterns are anchored: a bare family name such as `tool.start` matches nothing - write `tool.start.*`.

## Configuring hooks in the interface

Open **Chat settings → Addons → Hooks**. On this page you can:

- use the **Enable hooks** master switch: when it is off, no hook of this chat runs, whatever the per-hook switches say;
- search hooks and group the list;
- see each hook's event pattern, target pattern and execution flow as chips on the card, and read its description, body and metadata;
- switch an individual hook on or off;
- use **Enable unchanged hooks by default** for hooks without an explicit override;
- open, reveal or delete a hook file;
- press **Refresh** to rescan the disk.

Hooks are Chat-level settings: they do not belong to a single agent, so there is no per-agent page for them. The hook set inherits from **Application → Chat profile**; the inheritance selector on the page chooses the level. If your hook files are in an unusual folder, connect it in **Chat settings → Addons → Additional Sources per Type → Hooks**.

## If a hook does not work

| Problem | What to check |
|---|---|
| The hook loads but never fires | `hook-type` or `hook-target` matches nothing. Patterns are anchored and case-insensitive: write `tool.start.*`, not `tool.start`; `native.fs-*`, not `fs-*`. Check the event name spelling - an outcome or decision typo makes the hook never match. |
| The hook fires but its decision is ignored | It is `parallel` or `fire-and-forget`, so nobody reads its verdict. Set `execution-flow: sequential`. |
| The guard fails open | A timeout, an exception or a malformed return is treated as "no opinion". Check the card diagnostic and the log; raise `timeout` if the body is legitimately slow. |
| A `tool.confirm` hook cannot lift a denial | Lifting a pending `disallow` requires `override` in the verdict; by default a hook cannot pierce a memorized "no" or an `AlwaysDisallow`. |
| A `message.user.*` hook fires twice for one send | The send fires both `submit` and `insert.pre`. Subscribe to one point, not the whole family. |
| An out-of-process hook fails to load | It must declare `json-output: true`. Lua hooks must not declare `json-output` - Lua has no stdout channel and reports its verdict directly. |
| The hook does nothing when tools are called from Lua | A Lua hook runs in the chat's Lua state; a hook that calls tools through the Lua API re-enters the tool pipeline with source `script`. Keep such hooks narrow in `hook-type`. |
| `run-terminal` in a hook | Not supported: hooks never open a terminal. |

## If you are an agent

Hooks are not callable and do not appear as tools; you cannot run or invoke one. To add a hook, write `hooks/<name>.<ext>` in an addon source (`.agents/` in the working directory, `.llmassist/packs/<pack>/`, or `%LOCALAPPDATA%\.llmassist/`). After writing the file, the change is picked up when your current step ends; if you need it in the same run, call `dass.addon.reload()` once from Lua after the last write. Verify a hook by triggering the event it matches and watching whether the call behaves differently - a hook with the wrong `hook-type` loads perfectly and does nothing.

The complete list of event types, their payload fields, the decision words and the verdict document are described in [Authoring hooks](../authoring/hooks.md).

## See also

- [Addons](../addons.md) - what addons are and how to configure them.
- [Addon packs](packs.md) - where hook files are found.
- [Tools](tools.md) - tool calls are the main events hooks react to.
- [Lua scripts](lua-scripts.md) - Lua code shared with hooks and other addons.
- [Authoring hooks](../authoring/hooks.md) - how to write a hook file.
