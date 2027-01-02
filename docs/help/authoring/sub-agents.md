---
order: 130
description: "Authoring sub-agents: AGENT.md file format, tool lists with specifiers, skills, nested sub-agents, memory blocks, model override and invocation rules."
tags: [authoring sub-agent, sub-agent file, AGENT.md, frontmatter, tools, skills, memory-blocks, agent-callsub]
---
# Authoring sub-agents

This page is the complete contract for a sub-agent file. For what a sub-agent is and how it behaves in the interface, see [Sub-agents](../addons/sub-agents.md).

## File and name

A sub-agent lives in the `agents/` folder of an addon pack in one of two forms:

- a folder with a fixed file inside: `agents/<name>/AGENT.md` (or `AGENT.mdx`);
- a single file: `agents/<name>.md` (or `.mdx`).

If both forms exist for the same name, the folder form is used. The sub-agent name is the folder or file name and must follow the rules: lowercase Latin letters, digits and hyphens, up to 64 characters, no leading or trailing hyphen, no two hyphens in a row. The `name` field in frontmatter must equal the folder or file name.

The file is markdown with a frontmatter block between two lines of `---`, followed by the instructions for the sub-agent:

```markdown
---
name: researcher
description: Researches a topic on the web and returns a concise report with sources.
model: deepseek-chat
allowed-tools: [web-search, web-fetch]
available-tools: [fs-read_entry]
disallowed-tools: [fs-delete_file]
skills: [release-notes]
memory-blocks:
  project-notes: read-only
---
You are a focused research assistant. Search, open the most relevant pages, cross-check
the facts and answer with a short report and inline source links.
```

The text after the closing `---` is the sub-agent's instructions. It works like the system prompt of an ordinary agent: describe the role, the working rules and the expected answer format.

## Fields

Common fields (`title`/`display-name`, `category`, `tags`, `icon`, `order`, `aliases`, `enabled`, `visibility`) are described in [Common frontmatter fields](frontmatter.md). A sub-agent adds these fields:

| Field | What it means |
|---|---|
| `name` | The sub-agent name. Must match the folder or file name. |
| `description` | Shown to the calling model and used by addon search. Write when to call this sub-agent and what it will return. |
| `model` | The model used by this sub-agent. If omitted, the chat's **Agentic tools model** role is used; if that role is empty, the chat model is used. |
| `available-tools` | Tools the sub-agent may use with the normal confirmation rules. Write tool names as a comma-separated string or as a YAML list. |
| `allowed-tools` | Tools the sub-agent may use without asking for confirmation (always approved for this sub-agent). If a tool is in both lists, this list wins. |
| `disallowed-tools` | Tools blocked for this sub-agent (always disallowed). This list wins over both other lists. |
| `skills` | Skill names the sub-agent may load. Only the listed skills are available to the sub-agent. A name that does not match an available skill causes an error when the sub-agent is launched. |
| `sub-agents` | Names of other sub-agents this sub-agent may call with its own `agent-callsub` tool. |
| `memory-blocks` | Memory blocks the sub-agent can use. Write a mapping `block-name: mode` to choose a mode for each block, or a YAML list of names to give all of them the default `standard` mode. Modes: `standard` (read and write), `read-only`, `write-only`. |

The sub-agent does not inherit the calling agent's tools. Its tool list is built from the three tool lists in its own frontmatter, so list every tool it needs.

### Tool names and specifiers

Each tool entry is a tool name, optionally followed by a specifier in parentheses:

```yaml
available-tools:
  - fs-read_entry
  - shell-bash(git:*)
```

The tool name may be the tool's primary name or one of its aliases. The specifier narrows the rule for that call; it uses the same pattern syntax as the tool's specifier rules (for example `git:*` for shell commands). When the sub-agent runs, a tool from `available-tools` uses the normal confirmation policy, a tool from `allowed-tools` is approved automatically, and a tool from `disallowed-tools` is blocked.

## Template sub-agents

Sub-agents can also be created from templates in the prompt manager. Such a sub-agent appears in the same list with source **Template**. Its body is an LLT template, so it can declare parameters in the template metadata and read them in the body.

## Invocation contract

A sub-agent is called in two ways:

- **By an agent** with the `agent-callsub` tool: the tool takes `agentName`, `input` and `wait` (default `true`). With `wait: true` the call returns the sub-agent's last message; with `wait: false` it returns a task id and the task continues in the background, where it can be managed with `agent-task_list`, `agent-task_wait`, `agent-task_continue` and `agent-task_cancel`.
- **By the user** with `/agent:<name> <message> [wait=true|false]`. `wait` defaults to `true` and appends the sub-agent's last answer to the message. `wait=false` returns immediately.

When the sub-agent is launched, the listed skills and memory blocks are attached to it, the listed tools are resolved, and the listed nested sub-agents become available to it through its own `agent-callsub` tool. As with chat agents, the sub-agent's behaviour policy decides which tool actions run automatically and which need confirmation or are blocked.

Template-backed sub-agents behave the same way as file sub-agents at invocation time.

## Checking and common mistakes

After editing the file, save it. The change is picked up without a restart (or at the end of the assistant's current step if the assistant wrote the file). Check the card in **Chat settings → Addons → Sub-Agents** for diagnostics and warning labels, then call the sub-agent with `/agent:<name> <message>` or ask an assistant to call it with `agent-callsub`.

For a diagnostic view of a written addon, call `addon-info` with the addon name: it says explicitly when the addon is absent from the addon set (a disabled pack or a file outside the scanned folders), when it has a fatal diagnostic, and when it is disabled for the agent - and it shows the addon's diagnostics, fatal or not.

Common problems:

- **`name` does not match the folder or file.** The card shows `Name/File Mismatch`; fix the name or rename the file.
- **No frontmatter or no `description`.** Add the `---` block with `name` and `description`.
- **Name contains invalid characters.** Use lowercase Latin letters, digits and single hyphens.
- **Warning label `Tool ... does not exist`.** A tool name in `available-tools`, `allowed-tools` or `disallowed-tools` is wrong or that tool is not available. The sub-agent can still load, but the reference does not resolve.
- **Warning label `Skill ... does not exist` / `Sub-agent ... does not exist` / `Memory block ... does not exist`.** Fix the name or create the referenced addon or memory block.
- **`agent-callsub` says the sub-agent is not available.** The sub-agent is turned off for the calling agent, its file has an error, or the name is wrong.
- **The sub-agent starts but reports a missing skill or memory block.** Missing names from `skills` and `memory-blocks` are reported as errors when the sub-agent is launched.

## See also

- [Sub-agents](../addons/sub-agents.md) - what a sub-agent is and how to use and configure it.
- [Common frontmatter fields](frontmatter.md) - fields shared by all addons.
- [Authoring skills](skills.md) - skills the sub-agent can load.
- [Authoring addons](../authoring.md) - where addon files go and how to check them.
