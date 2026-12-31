---
order: 20
description: Three mutually exclusive modes on the chat input rail - no-files blocks tools that touch files, approve-all approves every pending tool confirmation and deny-all refuses them.
tags: [no-files, no files mode, approve-all, deny-all, confirm, files, filesystem, mode, workflow, hook, prompt context]
---

# Simple Tool Control Panel

This pack adds three switches to the chat input rail that are mutually exclusive - only one can be on at a time, and turning one on turns the other two off:

- **`No files`** - keeps the assistant away from the filesystem: tools that touch files, run shells or edit addons are blocked.
- **`Approve all`** - approves every tool call that would ask you for confirmation, so the assistant works without interruptions.
- **`Deny all`** - refuses every tool call that would ask for confirmation, so nothing needing your approval runs.

Clicking the lit button turns the mode off. The active mode belongs to the chat: it is saved with the chat, so reopening a chat restores it.

## What is in the pack

| File | What it does |
|---|---|
| `hooks/no-files-guard.lua` | Blocks tool calls that touch files, run processes or edit addons while no-files mode is on. |
| `hooks/confirm-all-guard.lua` | Approves tool calls waiting for confirmation while approve-all mode is on. |
| `hooks/deny-all-guard.lua` | Refuses tool calls waiting for confirmation while deny-all mode is on. |
| `context/no-files-mode.lua` | Tells the model that no-files mode is on, and announces when it turns off. |
| `scripts/lua/no-files.lua` | The mode state and the three buttons on the input rail. |
| `help/simple-tool-control-panel.md` | This page. |

## No-files mode

Turn it on when you want to talk with the model without it reading, searching, creating, editing or deleting any files - for a pure question-and-answer chat or when any file access would be unwanted.

While the mode is on, the assistant may still answer, search the web, read memory and use any other tool that does not touch files, but every tool call that touches files is rejected by the `no-files-guard` hook with a reason the model can read. That covers:

- filesystem tools - listing directories, reading, searching, creating, editing and deleting files;
- shells, terminals and external processes - the shell, Python and Lua execution tools can read and write files through code;
- addon editing, which writes addon, prompt and script files on disk.

Your own `/tool:<name>` calls are not blocked - the mode limits the assistant, not you.

The model sees a `no-files-mode` instruction telling it that files are blocked and to answer from the conversation instead. When you switch the mode off, the model sees a short notice that file tools are available again.

## Approve all and deny all

Both modes act on the confirmation step: the moment a tool call would show you a confirmation card asking whether it may run.

- **`Approve all`** answers every such request with **approve** in your place - you are not asked and the call runs. Use it when you trust the assistant to continue on its own.
- **`Deny all`** answers every such request with **reject** - the call does not run and the model reads the reason that deny-all is on. Use it as a brake that stops the assistant from doing anything that needs your approval.

Neither mode lifts a refusal that comes from the tool policy itself: a tool the policy already forbids stays forbidden, whatever the buttons say.

## Configuring

- **The hooks** - **Chat settings → Addons → Hooks**: `no-files-guard`, `confirm-all-guard` and `deny-all-guard` can each be switched off. The `no-files-guard` hook's **Parameters** block has three fields: `allow` (comma-separated tool names always allowed in no-files mode), `block` (always blocked) and `reason` (the text the model reads, `{0}` is the tool name).
- **The prompt context** - switchable per agent in **Chat settings → <agent> → Context**; it is on by default.
- **The Lua script** - **Chat settings → Addons → Lua scripts**: the script `no-files` provides the buttons; switch it off to remove them.

## Troubleshooting

| Symptom | What to check |
|---|---|
| The rail buttons are missing | The Lua script `no-files` is off or failed to load: **Chat settings → Addons → Lua scripts**, look at its card. |
| File tools are not blocked | No-files mode is off, the hook `no-files-guard` is off, hooks are disabled in the chat, or the call comes from a script or from your own `/tool:` command - the guard blocks only calls the model started. |
| A tool that does not touch files is blocked | Its behaviours include a filesystem or process flag, or it is listed in `block`. Add its name to `allow` in the hook parameters. |
| The model does not notice the mode | The `no-files-mode` context is off for this agent. |
| Approve all does not approve a call | The hook `confirm-all-guard` is off, hooks are disabled in the chat, or the policy already refuses the call - approve-all only answers pending confirmation requests. |
| A tool never asks for confirmation with Deny all on | That is the mode working: the request is refused before you see the card. Turn the mode off to be asked again. |

## If you are an agent

- You cannot press the buttons and cannot switch a mode on or off yourself. The `no-files-mode` prompt context tells you whether no-files mode is on; it is read-only.
- While no-files mode is on, do not try to read, list, search, create, edit or delete files, run shells or scripts, or edit addons and prompts: the `no-files-guard` hook rejects such calls and returns the reason. Answer from the conversation and from tools that do not touch files, and tell the user they can switch the mode off with the buttons on the input rail.
- Approve-all and deny-all only change how the confirmation step answers; the model does not get a context for them - it sees approved calls run or refused calls with the reason.
