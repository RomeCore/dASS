---
order: 30
description: "Authoring a tool.result hook: when it runs in the tool pipeline, the payload fields it receives, how it may rewrite the model-facing result and markdown flag, and the pitfalls."
tags: [tool.result, tool hook, hook type, tool pipeline, result rewrite, markdown, verdict]
---
# tool.result.{source}.{status}

A `tool.result` hook runs **after** the call is settled: the status is final, the text the model will read exists, and the synchronization lock is released. The point is for auditing and for fixing up what the model reads - it cannot change what happened.

## Events

| Event | Runs for |
|---|---|
| `tool.result.chat-run.success` | a successful call the agent chose |
| `tool.result.*.error` | any failure, whatever launched it |
| `tool.result.{chat-run,agent-task}.rejected` | refusals, not user cancellations |
| `tool.result.script.*` | a tool a Lua script called |
| `tool.result.*` | every settled call |

`source` is `chat-run`, `chat-restart`, `command`, `agent-task` or `script`; `status` is `success`, `error`, `cancelled` or `rejected`. Putting the outcome in the name is what lets a hook target a single case without branching in its body.

The target is `{origin}.{name}`, for example `native.fs-edit`.

## Payload

| Field | Type | Meaning |
|---|---|---|
| `tool` | string | the **bare** tool name, for example `fs-edit`; the origin-qualified name is in `hook_target` |
| `source` | string | who launched the call |
| `status` | string | `success`, `error`, `cancelled` or `rejected` |
| `arguments` | object or nil | the argument set the call ran with |
| `behaviour` | list or nil | behaviour flags in kebab case |
| `result` | string or nil | the text the model will read |
| `markdown` | bool | whether that text is Markdown |
| `error` | string or nil | the exception message, filled for the `error` outcome only |
| `error_type` | string or nil | the exception type name, likewise |
| `chat_id`, `agent_id` | number / string or nil | the owning chat and agent |

For an out-of-process engine these arrive as variables of the same names; with `json-input: true` the two structures are JSON text. `hook_type` and `hook_target` are separate variables in every engine.

## Verdict

| Field | Type | Effect |
|---|---|---|
| `result` | string | replaces the model-facing text; empty or whitespace is ignored |
| `markdown` | bool | replaces the call's Markdown flag |

```lua
return { result = payload.result:gsub("/home/[^/]+/", "~/") }
return { result = "The file does not exist; use fs-glob to find it.", markdown = false }
return previous
```

## What the pipeline does with it

- The status, the structured result and the attachments are already final and stay untouched.
- Settlement has already filled a default text when the tool produced none, so `payload.result` is never empty for a hook.
- Hooks run in order, after the lock, before the cancellation source is released. A hook that reads the file the call just wrote takes no lock.
- A blocking message - an out-of-process hook exiting with code 2 - has nothing to stop here: the call is over, and the message is only logged.
- This point has no `decision`: a result hook cannot refuse or approve anything.

## What bites

- `result = ""` does not blank the text; the empty value is ignored on purpose.
- A result hook cannot turn a failure into a success. If the outcome matters, the call already had it.
- A `markdown` value without `result` is applied to the existing text - useful for a hook that only reformats.
- A script-launched call arrives as `tool.result.script.<status>`, so a hook that matches only `chat-run` never sees the tools a script called.
- A Lua hook that calls a tool from this point re-enters the pipeline and fires this hook again for the nested call.

## See also

- [tool.start](tool.start.md) - the start point of the same call.
- [tool.confirm](tool.confirm.md) - the confirmation point of the same call.
- [Authoring hooks](../hooks.md) - the file format, frontmatter and body contract.
- [Tools](../../addons/tools.md) - what tool calls are.
