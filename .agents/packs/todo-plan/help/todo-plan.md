---
order: 10
description: An interactive todo list for the chat and a plan mode that blocks tools changing anything until you approve the plan.
tags: [todo, plan, plan-mode, checklist, workflow]
---

# Todo & Plan Mode

This pack adds two things that work together: a **todo list** for the current chat and a **plan mode**, in which the assistant may only read and investigate until you approve its plan.

Use it when a task is big enough that you want to see the plan before anything is changed: turn plan mode on, describe the task, read the proposed plan, approve or reject it. After approval the steps become the todo list and the assistant works through it.

## What is in the pack

| File | What it does |
|---|---|
| `tools/todo.lua` | The `todo` tool the assistant calls to change the list. |
| `tools/plan-propose.lua` | The `plan-propose` tool: shows the plan with **Approve** and **Reject** buttons. |
| `commands/plan.lua` | The `/plan` slash command. |
| `context/plan-mode.lua` | Tells the model that plan mode is on and what to do, and announces when it turns off. |
| `context/todo-list.lua` | Shows the model the current list and announces when it becomes empty. |
| `hooks/plan-mode-guard.lua` | Blocks tool calls that change anything while plan mode is on. |
| `scripts/lua/todo-plan.lua` | Shared state, the todo list storage and the controls. |
| `help/todo-plan.md` | This page. |

## Plan mode

### Turning it on

- **The button on the input rail** - `Plan mode`, left side above the input; it is lit while the mode is on. One click toggles the mode.
- **`/plan`** - the same toggle from the keyboard; `/plan on` and `/plan off` set the state explicitly.
- **`/plan <task>`** - turns plan mode on and sends `<task>` to the assistant as a normal message.

`/plan` without a task does not send anything to the model.

### What happens while it is on

The assistant can still read, search, list files and fetch pages, but every tool call that changes something (editing or deleting files, running processes and terminals, writing memory, changing the database, the clipboard, settings or addons) is rejected by the `plan-mode-guard` hook with a reason the model can read. The `addon-*` tools (`addon-search`, `addon-list_available`, `addon-info`, `addon-use`) only look addons up, so they stay available - the assistant can still find the skills, sub-agents and tools a plan may need. Your own `/tool:<name>` calls are not blocked - the mode limits the assistant, not you.

The model sees a `plan-mode` instruction telling it to investigate and then call `plan-propose` with a short summary and an ordered list of steps.

### Approving the plan

`plan-propose` renders a card with the summary and the numbered steps and waits:

- **Approve** - plan mode turns off, the steps replace the todo list, and the assistant continues with the first step.
- **Reject** - type a comment and click **Reject**: the mode stays on and the model sees your comment to revise the plan.

If nobody answers within ten minutes the call fails and plan mode stays on.

The mode belongs to the chat: it is saved with the chat, so reopening a chat that was left in plan mode opens it in plan mode. `/plan off` turns it off.

## Todo list

The list is per chat. Each item has an id, a text and one of three statuses: `pending`, `in_progress`, `completed`.

The assistant changes it with the `todo` tool and sees the current list through the `todo-list` prompt context, which prints:

```
Current todo list (change it with the todo tool; mark the step you are working on in_progress and close finished steps with complete):
#1 [~] Write the parser
#2 [x] Read the source
```

`[ ]` is pending, `[~]` is in progress and `[x]` is completed.

### The overlay window

As soon as the list is not empty, a **Todo** window appears over the conversation. It belongs to you:

- collapse it in place or hide it into the chat's tray - the window remembers that and stays that way;
- drag it wherever it is comfortable;
- the header shows the done/total counter.

Inside the window you can:

- click a checkbox to mark an item completed or pending;
- edit the text and click **OK** to save it;
- click **X** to remove an item;
- type into the bottom field and click **Add** to add an item.

Your changes go to the same list the model sees, so an item you tick or fix is what the assistant reads in its next request.

The window disappears when the list becomes empty (`clear`, or removing the last item).

## Configuring

- **Tools** - `todo` and `plan-propose` are ordinary tools: enable them per agent in **Chat settings → <agent> → Tools**.
- **Prompt contexts** - both are switchable per agent in **Chat settings → <agent> → Context**; they are on by default.
- **The hook** - **Chat settings → Addons → Hooks**: `plan-mode-guard` can be switched off, and its **Parameters** block has three fields: `allow` (comma-separated tool names always allowed in plan mode, by default `todo, plan-propose`), `block` (always blocked; naming an `addon-*` tool here blocks it too) and `reason` (the text the model reads, `{0}` is the tool name).
- **The command** - **Chat settings → Addons → Commands**: `/plan` can be switched off.

## Troubleshooting

| Symptom | What to check |
|---|---|
| The rail button is missing | The Lua script `todo-plan` is off or failed to load: **Chat settings → Addons → Lua scripts**, look at its card. |
| Plan mode does not block anything | The hook `plan-mode-guard` is off, or hooks are disabled in the chat, or the call comes from a script or from your own `/tool:` command - the guard blocks only calls the model started. |
| A read-only tool is blocked | Its behaviours include something outside the read-only list, or the tool declares none. Add its name to `allow` in the hook parameters. |
| No Todo window | The list is empty, or you closed the window earlier - it returns when the list goes empty and fills again. |
| The model does not notice the list | The `todo-list` context is off for this agent. |
| `plan-propose` fails immediately | `steps` must contain at least one non-empty string. |

## If you are an agent

- Change the list with the `todo` tool: `add`, `update`, `complete`, `reopen`, `remove`, `clear`, `list`. Every call returns the current list with its ids.
- In plan mode, propose the plan with `plan-propose`: `summary` plus `steps`. Approval turns plan mode off and makes the steps the todo list.
- You cannot run the `/plan` command - it is user-only. The `plan-mode` and `todo-list` prompt contexts show you the current state; they are read-only.
