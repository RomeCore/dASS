---
order: 45
description: "Memory blocks are BLOCK.md addons that give an agent long-term storage for semantic facts and episodic logs, shared across chats and configurable per agent."
tags: [memory, memory block, memory blocks, BLOCK.md, facts, logs, long-term memory, addon]
---
# Memory blocks

A **memory block** is a named long-term storage the assistant can read and write. It keeps two managed kinds of memory: **facts** - short durable statements such as a user preference or a project decision - and **logs** - a timeline of events describing what happened. Besides them, the block's folder can hold arbitrary files and data of your own.

Unlike the conversation history, a memory block is not limited to one chat. You define it once as an addon file, attach it to the agents that should use it, and the same stored knowledge is available in every chat where those agents run.

A memory block is useful when the assistant should remember something between conversations: user preferences, project constraints, decisions, or the story of a long-running game or workflow.

## Where memory block files live

A memory block is a folder inside the `memory/` folder of an addon pack: `memory/<name>/BLOCK.md`. Unlike skills and sub-agents, the single-file form is not supported - the folder form with the `BLOCK.md` file is required. The block name is the folder name and must follow the usual addon name rules: lowercase Latin letters, digits and single hyphens, up to 64 characters.

A minimal block file looks like this:

```markdown
---
name: project-notes
description: Durable facts and decisions about the current project.
mode: standard
facts-enabled: true
logs-enabled: false
---
Store only durable project facts: architecture decisions, conventions, constraints and agreed plans.
Do not store temporary experiments or content already present in the repository.
```

The frontmatter sets the defaults, and the text after the closing `---` is the **contract**: the instructions the model reads when it works with the block. To find out where packs and their `memory/` folders are located, see [Addon packs](packs.md). For the full file format - every field, access mode and the contract - see [Authoring memory blocks](../authoring/memory-blocks.md).

The stored data lives in a `data` folder next to `BLOCK.md`. Keep the whole block folder together to move, copy or back up the memory.

The block folder is not limited to facts and logs: besides `BLOCK.md` and `data/`, you can keep arbitrary files and data in it - notes, exports, attachments or anything the block's contract refers to. dASS does not touch those files, and the block definition treats them as its own data.

## What a block stores

| Storage | What it holds | How it is used |
|---|---|---|
| Facts | Short durable statements with an importance score from 0.0 to 1.0. | Semantically searched by meaning and keywords. A superseded fact is replaced by a newer one, a forgotten fact is hidden from search but kept restorable. |
| Logs | An immutable narrative of events with a start time, importance and optional alternative timeline. | Searched by keywords or listed by a time window (real date/time and/or a custom timeline ordinal). A log cannot be edited, only deleted. |
| Arbitrary files | Anything you put in the block folder besides `BLOCK.md` and `data/`. | Not indexed or managed by dASS - the block's contract or a script decides how to use them. |

A block can enable facts, logs or both with `facts-enabled` and `logs-enabled`. Facts also need an embedding model: the block can name one in `embedding-model`, otherwise the chat's embedding model is used. Changing the model re-indexes the stored facts for the new model.

## How a memory block is used

Everything about memory depends on the chat and agent settings. Memory is disabled by default, so turn it on in **Chat settings → Memory** (**Enable conversation memory**) and for the agent in **Chat settings → <agent name> → Memory** (**Enable agent memory**). Blocks are not attached to an agent by default either: enable the block on the agent's **Memory** page.

A block reaches the model in three ways:

1. **Manual control by the agent.** With **Manual control (via tools)** turned on in the chat's memory options, the agent sees the attached blocks in its instructions and can call the `memory-*` tools to search, store, supersede or forget facts and to append, search, view or delete logs. The agent reads a block's contract with `addon-use("memory/<name>")`. A tool is available only if the block allows the action and has the needed storage enabled.
2. **Automatic retrieval.** With **Automatic retrieval** turned on, before the agent answers the first response of a round a separate retrieval task searches the readable blocks and injects a short digest of relevant facts and logs into the agent's private context. Only the agent sees this digest, not the chat.
3. **Automatic recording.** With **Automatic recording** turned on, after the agent finishes its turn a separate recording task reads the latest round and writes the important facts and a short log summary into the writable blocks.

Sub-agents and `agent-call` can also receive memory blocks. In a sub-agent file the `memory-blocks` field lists the blocks to attach and the mode for each; see [Authoring sub-agents](../authoring/sub-agents.md). The mode decides whether the task can read, write or both.

### Memory tools

With manual control enabled, the agent may use these built-in tools:

| Tool | What it does | Requires |
|---|---|---|
| `memory-retrieve_fact` | Searches facts in the chosen blocks by a query and returns them with IDs. | Reading and facts enabled. |
| `memory-store_fact` | Stores a new fact with an importance score. May supersede a very similar fact or report a conflict. | Writing and facts enabled. |
| `memory-forget_fact` | Deletes a fact by its ID; by default the fact is hidden and can be restored later. | Writing and facts enabled. |
| `memory-append_log` | Appends a new event log entry. | Writing and logs enabled. |
| `memory-search_log` | Searches logs by keywords. | Reading and logs enabled. |
| `memory-view_logs` | Shows logs by real time and/or alternative timeline window. | Reading and logs enabled. |
| `memory-delete_log` | Permanently deletes a log by its ID. | Writing and logs enabled. |
| `memory-clear` | Removes all facts and/or logs from a block, keeping the block itself. | Writing. |

The agent's behaviour policy decides whether these actions run automatically or need confirmation. Their confirmation categories are the **Semantic memory** ones in the agent's Tools settings.

## Configuring memory blocks in the interface

Open **Chat settings → Memory**. This page contains:

- **Memory options** - inherited settings chosen by the selector at the top of the group: **Enable conversation memory**, **Manual control (via tools)**, **Automatic retrieval** and **Automatic recording**.
- The list of every memory block dASS has found. Search by name, description or tag and group the list by pack or category. Each card has the **Facts** and **Logs** actions that open the block's data, plus the usual file actions to open, show or delete the block file.

Open **Chat settings → <agent name> → Memory** to configure a particular agent:

- **Enable agent memory** - turns memory on or off for this agent.
- **Memory blocks** - the set of blocks attached to the agent, with an inheritance selector for **Application**, **Chat profile** and **Agent**. Each card has **Enabled**, **Access mode** (`Read & Write`, `Read only`, `Write only`), **Embedding model**, and the **Facts** and **Logs** actions. A block is off until you turn **Enabled** on.

Access mode is what the block allows: `Read & Write` lets the agent read and write, `Read only` only reads, `Write only` only writes.

### Viewing and editing facts and logs

Press **Facts** or **Logs** on a block card to open the block's data dialog.

In the **Block facts** dialog you can:

- search facts by text with a minimum **Importance** filter;
- press **Add** to store a fact with a text and an importance score;
- replace a fact with a newer version (**Supersede**), marking the old one as superseded;
- delete a fact softly so it is hidden from search (**Delete**);
- press **Delete all facts** to remove every fact from the block permanently.

In the **Block logs** dialog you can:

- search logs by text, or switch **By time** to filter by date/time and by alternative timeline ordinal;
- press **Add** to append a log with text, importance, start/end time and optional timeline fields;
- delete a log permanently (**Delete**) - logs are immutable, so there is no edit action;
- press **Delete all logs** to remove every log from the block permanently.

## If a memory block does not work

Check the simple settings first:

| Problem | What to check |
|---|---|
| No blocks appear in the list | The block file is not in `memory/<name>/BLOCK.md` inside an addon source, or the pack is turned off. See [Addon packs](packs.md). |
| The block appears but the agent ignores it | Memory is off for the chat or for the agent, or the block is not enabled on the agent's **Memory** page. |
| The agent sees the block but cannot use it | **Manual control (via tools)** is off in the chat's memory options, or the block's access mode does not allow the action, or facts/logs are disabled for the block. |
| Automatic retrieval or recording does nothing | The matching option is off, memory is off for the chat or agent, or no writable/readable block with the needed storage is attached. Also check that the chat has models assigned for the memory retrieval and memory recording roles. |
| Storing a fact fails | The block has facts disabled or no embedding model can be resolved. Check `facts-enabled` and `embedding-model`, or the chat's embedding model. |
| Arbitrary files in the block folder disappeared | Only `BLOCK.md` and `data/` are reserved by dASS; keep custom files outside `data/` and do not replace `BLOCK.md`. |

If a card shows a diagnostic message, the file has a problem - missing `description`, a name that does not match the folder, or a wrong field value. See [Authoring memory blocks](../authoring/memory-blocks.md).

## If you are an agent

To create a memory block, write `memory/<name>/BLOCK.md` inside an addon source: `.agents/` in the working directory for a project block, `.llmassist/packs/<pack>/` for a pack, or `%LOCALAPPDATA%\.llmassist/` for a block available on the whole machine.

Make `name` match the folder name and write a clear `description` and a contract in the body telling the model what to store and what not to store. After writing the file, the change is picked up when your current step ends; if you need the block in the same run, call `dass.addon.reload()` once from Lua after the last write. Then check that `addon-search` finds the block and read its contract with `addon-use("memory/<name>")`.

Memory blocks are data addons: the model cannot attach them to an agent or change chat memory settings by itself - ask the user to enable them in the settings, or pass the block to a task with `allowedMemoryBlocks` where that is supported.

The complete file format is described in [Authoring memory blocks](../authoring/memory-blocks.md).

## See also

- [Addons](../addons.md) - what addons are and how to configure them.
- [Addon packs](packs.md) - where memory block files are found.
- [Sub-agents](sub-agents.md) - another way to give a task its own memory blocks.
- [Authoring memory blocks](../authoring/memory-blocks.md) - the full file format and contract.
