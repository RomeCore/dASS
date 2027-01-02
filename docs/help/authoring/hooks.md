---
order: 190
description: "Authoring hook addons: hooks/ file format, hook-type, hook-target, execution-flow, timeout, json-output, json-input, params-schema, tool, chat and task event types, verdict documents and common mistakes."
tags: [authoring hook, hook file, hooks/, hook-type, hook-target, execution-flow, timeout, verdict, decision, tool pipeline, chat events, task events]
---
# Authoring hooks

This page is the complete contract for a hook addon file. For what a hook is and how it behaves in the interface, see [Hooks](../addons/hooks.md). Common fields such as `title`, `category`, `tags`, `icon`, `order`, `aliases` and `enabled` are described in [Common frontmatter fields](frontmatter.md).

A hook is a single file in a `hooks/` folder. Its frontmatter says **which pipeline and which point of it** the hook runs at; its body returns a **verdict** the pipeline obeys. The body is not callable, not a tool, not a command.

## File and name

Hooks are **short format only**: `hooks/<name>.<ext>`, never a folder. The file name without the extension is the hook name, and `name` in frontmatter must equal it. The extension chooses the language and the frontmatter comment style:

| Extension | Language | Frontmatter | Needs |
|---|---|---|---|
| `.lua`, `.alua` | Lua (AsyncLua) | `--[[` ... `]]` | nothing, in-process |
| `.py` | Python | `"""` ... `"""` | `json-output: true`, Desktop build |
| `.sh` | Bash | `#---` ... `#---` | `json-output: true`, Desktop build |
| `.ps1` | PowerShell | `#---` ... `#---` | `json-output: true`, Desktop build |
| `.bat`, `.cmd` | Batch | `REM ---` ... `REM ---` | `json-output: true`, Desktop build, Windows only |

Lua is the default: every build has it, it runs in-process on AsyncLua (`await` works), receives the event payload as a Lua table and returns the verdict natively. An out-of-process hook **must** declare `json-output: true` - without it the addon fails to load, because a hook always answers with a structure.

```lua
--[[
name: secret-guard
description: Denies any filesystem tool call whose arguments name a secret file.
hook-type: tool.start.*
hook-target: "native.fs-*"
execution-flow: sequential
timeout: 2000
]]

local markers = { { "%.env$", "environment file" }, { "%.pem$", "PEM key" }, { "%.key$", "private key" } }
local templates = { "%.env%.example$", "%.env%.sample$" }

local function is_template(text)
	for _, pattern in ipairs(templates) do
		if text:find(pattern) then return true end
	end
	return false
end

-- Every string in the arguments is a candidate: a path can arrive as `path`, as the
-- `pattern` of fs-grep or inside the body of fs-write_file.
local candidates = {}
local function collect(node)
	if type(node) == "string" then
		candidates[#candidates + 1] = node
	elseif type(node) == "table" then
		for _, value in pairs(node) do collect(value) end
	end
end

collect(payload and payload.arguments)

for _, text in ipairs(candidates) do
	local lowered = text:lower()
	if not is_template(lowered) then
		for _, marker in ipairs(markers) do
			if lowered:find(marker[1]) then
				return {
					decision = "disallow",
					reason = string.format(
						"Blocked by the secret-guard hook: the %s call would touch a secret (%s: %s).",
						payload.tool or "tool", marker[2], text:sub(1, 120)),
				}
			end
		end
	end
end

return previous
```

## Frontmatter

| Key | Default | Meaning |
|---|---|---|
| `hook-type` | **required** | Anchored, case-insensitive glob over the event name. A missing or invalid pattern is an error. |
| `hook-target` | all targets | Anchored, case-insensitive glob over the target string: `{origin}.{name}` for a tool, `{sender id}.{sender name}` for a user message, `{agent id}.{agent name}` for an agent event, `{source id}.{task name}` for a task event. Turn-level points have no target. |
| `execution-flow` | caller's default: sequential at tool and task-start points, fire-and-forget at session and task-stop points | `sequential`, `parallel`, `fire-and-forget`. |
| `timeout` | awaited: 2000 ms, capped at 30000; fire-and-forget: none unless declared | Milliseconds an awaited hook gets before it is cancelled. Must be positive. |
| `json-output` | - | **Required on every out-of-process engine**, refused on Lua (Lua has no stdout and reports the verdict natively). |
| `json-input` | `auto` | `true` hands the payload to an out-of-process script as JSON text; `auto` passes the native structure (Bash and Batch always get JSON text). |
| `params-schema` | - | User-editable parameters on the card; read in the body as `params`. |
| `enabled`, `order`, `aliases` | - | Shared by every addon kind. |

`run-terminal` is refused for hooks. `hidden` is parsed but means nothing here: a hook is either enabled or not. Only a sequential hook can affect a call - a `parallel` or `fire-and-forget` hook gets no `previous` and its verdict is dropped.

## Hook types

Three pipelines are hooked: the **tool pipeline**, the **chat pipeline** and the **task pipeline**. Event names encode the point and, where relevant, the source, outcome or pending decision. Each hook type has its own page with its events, payload, verdict and pitfalls:

### Tool hooks

| Type | When it runs | Verdict |
|---|---|---|
| [`tool.start.{source}`](hooks/tool.start.md) | Before validation and the lock; may refuse the call or rewrite its arguments. | `decision`, `reason`, `arguments`, `persists_arguments` |
| [`tool.confirm.{source}.{pending}`](hooks/tool.confirm.md) | Inside the lock, after policy and before any approval surface; may answer in the user's place. | `decision`, `reason`, `arguments`, `persists_arguments`, `override` |
| [`tool.result.{source}.{status}`](hooks/tool.result.md) | After settlement, when the text is final; may rewrite what the model reads. | `result`, `markdown` |

### Chat hooks

| Type | When it runs | Verdict |
|---|---|---|
| [`message.user.submit.{direct,queue,edit}`](hooks/message.user.submit.md) | In the send pre-flight, before the draft is committed and before anything is written; may refuse the send. | `decision`, `reason` |
| [`message.user.insert.{pre,post}`](hooks/message.user.insert.md) | Around the write of the message; `pre` may refuse it, `post` has already happened. | `pre`: `decision`, `reason`; `post`: none |
| [`message.assistant.start`](hooks/message.assistant.start.md) | The pending assistant message exists, the request is not assembled yet; parallel (waited for, result dropped). | none |
| [`message.assistant.stop.{success,error,cancelled}`](hooks/message.assistant.stop.md) | The message reached a terminal status. | none |
| [`chat.turn.begin`](hooks/chat.turn.begin.md) | The multi-agent turn is about to start, before any agent is selected; may refuse the whole turn. | `decision`, `reason` |
| [`chat.turn.agent.begin`](hooks/chat.turn.agent.begin.md) | The orderer has to pick the next agent; may pick another one or end the turn. | `decision`, `agent`, `reason` |
| [`chat.turn.agent.continue`](hooks/chat.turn.agent.continue.md) | An agent runs again without a fresh selection: a resume or a tool cycle. | none |
| [`chat.turn.agent.stop.{status}.{reason}`](hooks/chat.turn.agent.stop.md) | One agent's turn is over; the last variant is `complete` or `interrupted`. | none |
| [`chat.turn.stop.{reason}`](hooks/chat.turn.stop.md) | The multi-agent turn is over, on every exit path: `complete`, `interrupted` or `cancelled`. | none |
| [`session.start`](hooks/session.start.md) | A chat has just been opened: every chat service is constructed and the history is loaded. | none |
| [`session.end`](hooks/session.end.md) | The chat is closing - another chat, a closed tab or the application - and its services are still alive for one call. | none |

### Task hooks

| Type | When it runs | Verdict |
|---|---|---|
| [`task.start.{source}.{new,continue}`](hooks/task.start.md) | The task is `Executing` and its first request has not run yet; may block the launch. | `decision`, `reason` |
| [`task.stop.{source}.{success,error,cancelled,blocked}`](hooks/task.stop.md) | The launch reached a terminal status, after the awaiting caller was already resumed. | none |

## Decision words

`decision` is shared by the tool start, tool confirm, message submit and task start points, and it does not mean the same thing everywhere:

| Word | At `tool.start` | At `tool.confirm` |
|---|---|---|
| `none` / absent | no opinion | no opinion, the pending decision is kept |
| `allow` | no objection | approve in the user's place: the user is not asked |
| `ask` | no objection | ask the user (or the tool's own approval surface) |
| `disallow` | refusal, status `Rejected` | final refusal, status `Rejected` |
| `error` | refusal, status `Error` | final refusal, status `Error` |

At `tool.start` a hook may also return `arguments` to replace the call's arguments, with `persists_arguments` deciding whether the replacement is kept. At `tool.confirm`, lifting a pending `disallow` requires `override`; by default `override` is `policy` and cannot pierce a memorized "no" or an `AlwaysDisallow`.

## What the body receives and returns

### Lua (AsyncLua)

- Runs in the chat's Lua state, in-process, with `await` available and the `dass.*` APIs present.
- Globals: `payload` (a table with the event data), `previous` (the previous hook's verdict or nil), `hook_type`, `hook_target`, and `params` when `params-schema` is declared.
- The body returns a verdict table (or `nil` for no opinion). Returning `previous` passes the previous verdict along unchanged.
- A runtime error, a timeout or a non-table return is treated as "no opinion".

A Lua hook that calls a tool through the Lua API re-enters the tool pipeline as the `script` source: no policy, no confirmation, no lock - but the start and result points fire again, so a hook that matches `tool.start.*` and calls a tool can re-enter itself. Keep such a hook narrow in `hook-type`, or do not call tools from it.

### Out-of-process languages

- Globals/inputs: `payload`, `previous`, `hook_type`, `hook_target` and `params`. With `json-input: true` the payload arrives as JSON text; Bash and Batch always get JSON text.
- `json-output: true` is required: the script writes its verdict as a JSON object to stdout.
- **Exiting with code 2 blocks the chain** with the error text as the message - at the start and confirm points this becomes a refusal, at the result point it is only logged. Any other non-zero exit is an error/no opinion as usual.
- `json-output` is a stdout structure, not plain text: a hook verdict is always an object.

### `params-schema`

A hook may declare `params-schema` in frontmatter; the body reads the user's values as `params`, separate from the event payload. See [Common frontmatter fields](frontmatter.md).

## Checking and common mistakes

After editing the file, save it. The change is picked up without a restart (or at the end of the assistant's current step if the assistant wrote it; `dass.addon.reload()` picks it up immediately inside the same run). Check the card in **Chat settings → Addons → Hooks** for diagnostics and the type/target/flow chips, then trigger the event the hook matches and watch whether the call behaves differently. A hook with the wrong `hook-type` loads and does nothing - the proof is a call that behaves differently, not a file on disk.

For a diagnostic view of a written addon, call `addon-info` with the addon name: it says explicitly when the addon is absent from the addon set (a disabled pack or a file outside the scanned folders), when it has a fatal diagnostic, and when it is disabled for the agent - and it shows the addon's diagnostics, fatal or not.

Common mistakes:

- **A bare family name** - `tool.start`, `tool.result`, `fs-*` - matches **nothing**: globs are anchored. Write `tool.start.*`, `native.fs-*`.
- **A typo in an outcome or decision name** (`tool.result.*.sucess`, `decision = "deny"`) makes the hook never fire: nothing validates `hook-type`, and an unknown decision word becomes "no opinion".
- **The chain replaces, it does not merge.** A hook with nothing to add must `return previous`, not `return {}`.
- **A timeout, a crash or an unparseable return is "no opinion".** A guard that fails lets the call through.
- **`json-output` on a Lua hook** is refused at load: Lua has no stdout channel.
- **At `tool.confirm`, `allow` skips the user.** Turning a pending `ask` into an approval is the point; lifting a pending `disallow` needs `override`, which defaults to `policy` and cannot pierce a memorized "no" or `AlwaysDisallow`.
- **The confirm hook runs for every decision**, including the ones already approved or refused. Target one case with the `{pending}` suffix instead of branching in the body.
- **The payload's `tool` is bare.** A guard that keys off the origin must use the `hook-target` glob or the `hook_target` global.
- **A `message.user.*` hook fires twice for a UI send** - at `submit` and again at `insert.pre`. Subscribe a guard to one point, not the family.
- **A refusal at `message.user.insert.pre` cannot keep the user's text:** the draft is already committed. Only `message.user.submit.*` refuses before that point.
- **The `submit` payload carries the text as typed.** A guard that keys on `/tool:...` sees the token, and the slash command has not run yet - it may rewrite the message afterwards.
- **`message.user.insert.post` has no verdict.** Its return value is dropped, and the hook's own writes may race with the next message.
- **`chat.turn.agent.begin` does not fire every cycle:** a forced agent and an agent continuing its own tool batch skip it; the continuation is reported by `chat.turn.agent.continue`.
- **A refusal at `chat.turn.agent.begin` ends the turn**, and at the first cycle the user sees the generic "agent selection failed" warning. Refuse the turn at `chat.turn.begin` when the reason has to reach the user.
- **An agent name that does not resolve at `chat.turn.agent.begin`** is a warning and "no opinion", not a refusal.
- **One turn call, one `chat.turn.stop`.** A follow-up barrier ends one turn and starts the next, so two answers in a row produce two stop events.
- **`chat.turn.agent.stop` fires per agent run, not per message:** a run with three tool batches is one agent stop and four message stops.
- **`session.end` runs on the closing path:** the chat scope is disposed right after the handler returns, so a hook that still has to resolve a chat service, start a turn or await anything may find the chat gone. Write with what is already in hand and return fast. A crash or a process kill runs nothing.
- **A session point is not "once per application run":** every opening fires `session.start`, temporary chats included, and a hook registered at run time from a script is already there when it fires.
- **`task.stop.*.error` is `AgentTaskStatus.Failed`:** the word does not follow the enum name, and `failed` matches nothing.
- **`task.start` is a gate as much as an event.** Only a sequential hook's verdict is read, so `fire-and-forget` or `parallel` gives up the power to block; an out-of-process hook exiting with code 2 blocks regardless.
- **`task.start` fires per launch, not per task.** `agent-call` followed by `agent-task_continue` on the finished task is two starts and two stops with the same `task_id`, the second suffixed `continue`.
- **A follow-up pushed into a running task is not a launch** and fires nothing; the `continue` events belong to a relaunch of a finished one.
- **A blocked launch reports `status: blocked` and `block_reason`, not `error`.** The caller that waited sees the reason as an exception; the one that did not wait reads it off the task.
- **Internal tasks fire too** - `chat-naming`, `chat-summarization`, `memory-recording`, `memory-retrieval`, `chat-agent-selection` - so `task.start.internal.new` runs on the first message of every chat. Narrow it with `hook-target`.
- **`task.stop` is forced fire-and-forget:** `execution-flow` is ignored, so stop hooks are not ordered among themselves and a verdict goes nowhere. An undeclared `timeout` is not bounded either.
- **`local payload = payload or {}` empties the payload** in Lua: the runtime reads the new local instead of the global, so the whole body sees an empty table and every field is `nil`, silently. Bind it under another name - `local p = payload or {}`.

## See also

- [Hooks](../addons/hooks.md) - what a hook is and how to use and configure it.
- [Common frontmatter fields](frontmatter.md) - fields shared by all addons, including `params-schema`.
- [Authoring tools](tools.md) - the tool pipeline hooks listen to.
- [Authoring Lua scripts](lua-scripts.md) - Lua code shared with hooks.
- [Authoring addons](../authoring.md) - where addon files go and how to check them.
