---
order: 135
description: "Authoring memory blocks: memory/<name>/BLOCK.md file format, mode, facts-enabled, logs-enabled, embedding-model, the usage contract body and how the stored data is kept."
tags: [authoring memory block, memory block file, BLOCK.md, memory/, frontmatter, mode, facts-enabled, logs-enabled, embedding-model, contract, memory]
---
# Authoring memory blocks

This page is the complete contract for a memory block file. For what a memory block is and how it behaves in the interface, see [Memory blocks](../addons/memory-blocks.md). Common fields such as `title`, `category`, `tags`, `icon`, `order`, `aliases` and `enabled` are described in [Common frontmatter fields](frontmatter.md).

## File and name

A memory block is a folder in the `memory/` folder of an addon pack with a fixed file inside:

```
memory/<name>/BLOCK.md
```

Only the folder form exists - there is no single-file form. The block name is the folder name and must follow these rules: lowercase Latin letters, digits and single hyphens, up to 64 characters, no leading or trailing hyphen, no two hyphens in a row. The `name` field in frontmatter must equal the folder name.

A memory block file is markdown: a frontmatter block between two lines of `---`, followed by the contract text:

```markdown
---
name: project-notes
description: Durable facts and decisions about the current project.
mode: standard
facts-enabled: true
logs-enabled: true
embedding-model: Ollama$embeddinggemma3:latest
---
Store only durable project facts: architecture decisions, conventions, constraints and agreed plans.
Record a log entry after each completed milestone.
Do not store temporary experiments or content already present in the repository.
```

## Fields

| Field | Values | What it does |
|---|---|---|
| `name` | text | The block name. Must match the folder name. |
| `description` | text | Shown to the user, to the model in the memory blocks section and in addon search. Write what the block is for and what it is reasonable to store in it. |
| `mode` | `standard` (default), `read-only`, `write-only` | Default access mode of the block: `standard` allows reading and writing, `read-only` only reading, `write-only` only writing. An agent can override it on the block's card. |
| `facts-enabled` | `true` (default) / `false` | Whether the block stores semantic facts. With both `facts-enabled` and `logs-enabled` false the block is unusable. |
| `logs-enabled` | `true` (default) / `false` | Whether the block stores episodic logs. |
| `embedding-model` | model name | The embedding model used for semantic fact search. When omitted, the chat's embedding model is used. An agent can override it on the block's card. |

Enum values accept kebab-case, snake_case or the plain name, case-insensitively (`read-only`, `read_only` and `ReadOnly` all work).

## Body: the usage contract

The block folder can also hold arbitrary data next to the memory database: any files and folders other than `BLOCK.md` and `data/` are left untouched by dASS and belong to the block. Use them for notes, exports or other payload the contract refers to.

The text after the closing `---` is the block's **contract** - not a description of the file, but instructions for the model on how to use this block. The model reads it:

- when it loads the block with `addon-use("memory/<name>")` during manual memory control;
- when the automatic memory retrieval and recording tasks are launched - the contract is included for each attached block.

Write it as a short instruction set:

- what belongs in the block (the subject and the level of detail);
- what does not belong in it (small talk, one-time details, duplicates of the repository);
- how to phrase facts and logs (language, conciseness, when to supersede an old fact, when to append a log, how alternative timeline counts) and how to store arbitrary files;
- any importance conventions specific to this block.

Placeholders, template syntax and `params-schema` are not interpreted here: the body is plain text returned as-is.

## Access modes

| Mode | Reads | Writes |
|---|---|---|
| `standard` | yes | yes |
| `read-only` | yes | no |
| `write-only` | no | yes |

Reading means searching or viewing facts and logs. Writing means storing, superseding, forgetting or clearing facts, and appending or deleting logs. A block with both `facts-enabled` and `logs-enabled` false is excluded from the agent's toolset and from the memory section even if it is attached.

The mode in the file is the default. On an agent's **Memory** page the block has an **Access mode** selector that overrides the default for that agent, and the memory block set of an agent is disabled by default - the block is attached only when enabled on the agent's card.

## Data folder and embedding model

Stored data lives in a `data` folder next to the block file: `memory/<name>/data/`. It holds the facts, logs and their indexes and belongs to the block folder - moving or copying the block folder moves the memory with it.

Facts are stored with vectors from the block's embedding model (`embedding-model`, the agent's override, or the chat's embedding model). Changing the model makes dASS rebuild the vector index from the stored fact texts the next time the block is opened, so facts remain searchable under the new model but the first operation after the change may take longer.

## How blocks are attached

- **Chat agents.** On the agent's **Memory** page: the memory block set is inherited from Application / Chat profile / Agent and disabled by default per agent, so each block is turned on explicitly for the agent that needs it.
- **Sub-agents.** In the `AGENT.md` frontmatter, `memory-blocks` takes a mapping `block-name: mode` or a list of names (all in `standard` mode). A name that does not match any block is reported when the sub-agent is launched. See [Authoring sub-agents](sub-agents.md).
- **`agent-call`.** The `allowedMemoryBlocks` argument takes block names from the blocks available to the sending agent.

## Checking and common mistakes

After editing the file, save it. The change is picked up without a restart (or at the end of the assistant's current step if the assistant wrote the file). Check the card in **Chat settings → Memory** for diagnostics, then attach the block to an agent in **Chat settings → <agent name> → Memory** and test a tool or the automatic retrieval/recording.

For a diagnostic view of a written addon, call `addon-info` with the addon name: it says explicitly when the addon is absent from the addon set (a disabled pack or a file outside the scanned folders), when it has a fatal diagnostic, and when it is disabled for the agent - and it shows the addon's diagnostics, fatal or not.

Common problems:

- **Name does not match the folder.** The card shows a name mismatch diagnostic; rename the folder or change `name`.
- **No `description`.** The card shows a diagnostic; add a description in frontmatter.
- **File is `memory/<name>.md` instead of `memory/<name>/BLOCK.md`.** The single-file form is not supported; the block does not load.
- **Block is attached but every tool says it is unavailable.** Check `mode`, `facts-enabled` and `logs-enabled`: the requested action may be disallowed for the block.
- **Facts cannot be stored.** `facts-enabled` is false or no embedding model can be resolved for the block or chat.
- **The model uses the block badly.** The contract in the body is the place to fix it - tell the model what to store, what to skip and how to phrase entries.

## See also

- [Memory blocks](../addons/memory-blocks.md) - what a memory block is and how to use and configure it.
- [Common frontmatter fields](frontmatter.md) - fields shared by all addons.
- [Authoring sub-agents](sub-agents.md) - the `memory-blocks` field of sub-agents.
- [Authoring addons](../authoring.md) - where addon files go and how to check them.
