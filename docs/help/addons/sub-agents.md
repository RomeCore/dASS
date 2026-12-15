---
order: 40
description: "Sub-agents are <agent>/AGENT.md or <agent>.md addons: predefined specialist agents with their own instructions, tools, skills, nested sub-agents, memory blocks and model that an assistant can call or the user can launch with /agent:<name>."
tags: [sub-agent, sub-agents, subagent, agent.md, AGENT.md, delegate, agent-callsub, addon]
---
# Sub-agents

A **sub-agent** is a ready-made specialist that the assistant can call to work on a separate task. It is stored as an addon file, and the text of the file describes what the specialist knows and how it should behave.

A sub-agent is useful when you want the assistant to delegate work without changing the chat itself. For example, you can create a sub-agent called `researcher` that has web search tools and a short instruction asking it to return a report with sources. During a conversation, the main assistant can hand a research question to that sub-agent, get the answer back and continue the conversation.

Do not confuse sub-agents with the chat agents from the chat's **Agents** settings. A chat agent takes part in the conversation and follows the chat's execution stages. A sub-agent is an addon you can call from different chats; it runs its own conversation with its own instructions and resources, and returns the result to the caller.

## Where sub-agent files live

A sub-agent is a file in the `agents/` folder of an addon pack. There are two ways to place it:

- as a folder with a file named `AGENT.md` inside: `agents/<name>/AGENT.md` (the file can also be `AGENT.mdx`);
- or as a single file: `agents/<name>.md` (or `agents/<name>.mdx`).

If both forms exist for the same name, dASS uses the folder form. The sub-agent name is the name of the folder or file, and it must follow a few rules: lowercase Latin letters, digits and single hyphens, no leading, trailing or doubled hyphen, up to 64 characters. The `name` field inside the file must be the same as the folder or file name.

A sub-agent file has a settings block (frontmatter) between two lines of `---` and then the instructions for the sub-agent:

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

Everything after the second `---` is the sub-agent's instructions. It works like the system prompt of an ordinary agent: tell the sub-agent its role, how it should work and how it should format the answer.

To find out where packs and their `agents/` folders are located, see [Addon packs](packs.md). For the full file format - every frontmatter field, tool lists, skills, memory blocks and model override - see [Authoring sub-agents](../authoring/sub-agents.md).

## How a sub-agent is used

A sub-agent can be called in two ways.

**By the assistant.** The sub-agents available to a chat agent are listed in the sub-agents section of its instructions by name and description. When the assistant decides that a task fits a sub-agent's description, it calls the `agent-callsub` tool with the sub-agent name, the input text and the `wait` flag:

- with `wait: true` (the default), the assistant waits for the sub-agent to finish and receives its last message as the result;
- with `wait: false`, the call returns a task id immediately and the sub-agent keeps working in the background. The assistant can then check the task with `agent-task_list`, wait for it with `agent-task_wait`, send another message with `agent-task_continue` or stop it with `agent-task_cancel`.

The `agent-call` tool can also run an ad-hoc agent with sub-agents passed to it through the `allowedSubAgents` argument.

**By the user.** You can launch a sub-agent directly from the chat by typing a command at the start of a message:

```
/agent:researcher Find recent articles about Avalonia UI and summarize them.
```

The command works like `agent-callsub`. By default `wait` is `true`: dASS waits for the sub-agent and adds its last answer to your message. If you do not want to wait, pass `wait=false` after the message; the sub-agent will continue in the background and you can return to it later.

A sub-agent can be turned off for a particular chat agent. In that case the agent does not see it in its instructions and cannot call it with `agent-callsub`. The user command `/agent:<name>` addresses the sub-agents available in the chat.

### Visibility and enabling

Each chat agent has its own list of sub-agents and their settings. On the agent's card you can turn a sub-agent on or off and choose its **Visibility**:

- **Listed in full** - the sub-agent's name and description are included in the agent's instructions;
- **Announced by name** - only the name is mentioned;
- **Depending on the prompt mode** - the name is announced in the hybrid prompt mode and is not announced in other modes;
- **Not announced** - the sub-agent is not mentioned in the instructions, but the assistant can still find it through addon search.

### Behaviour policy

Sub-agents perform tool calls on their own. **Chat settings → Addons → Sub-Agents** has a behaviour policy that the chat applies when it launches sub-agents, and the calling chat agent's own **Tools** behaviour policy also applies to its `agent-callsub` call. The policy decides which kinds of tool actions may happen automatically and which must be confirmed or are not allowed.

## Configuring sub-agents in the interface

Open **Chat settings → Addons → Sub-Agents** to see every sub-agent dASS has found. On this page you can:

- search and group cards;
- read the sub-agent's description and details;
- see warning labels when a sub-agent refers to a tool, skill, sub-agent or memory block that does not exist;
- open the file in the editor, show it in the explorer or delete it;
- press **Create** to create a new sub-agent file `%LOCALAPPDATA%\.llmassist\agents\<name>.md` with a template;
- adjust the behaviour policy switches for sub-agents in this chat.

To configure what a particular agent uses, open **Chat settings → <agent name> → Sub-Agents**. There you can:

- turn the sub-agent on or off for this agent;
- choose its **Visibility**;
- choose the **Model** the sub-agent uses (default or a specific model);
- edit **Parameters** for template sub-agents that declare parameters;
- turn the whole sub-agents category on or off for the agent.

The inheritance selector on the page chooses whether these settings come from the application, the chat profile or the agent itself.

If your sub-agent files are in an unusual folder, connect that folder in **Chat settings → Addons → Additional Sources per Type → Sub-agents**.

## If a sub-agent does not work

The card shows a message when a file cannot be read or understood, and the sub-agent is not offered to agents until the file is fixed.

| Message or problem | What to do |
|---|---|
| Missing YAML, Missing YAML Name, Missing YAML Description | Add the `---` frontmatter block and fill in `name` and `description`. |
| Name/File Mismatch | Make `name` match the folder or file name, or rename the folder or file. |
| Invalid Name Format | Use lowercase Latin letters, digits and single hyphens; at most 64 characters. |
| Warning label `Tool ... does not exist` | A tool listed in the sub-agent's tool lists does not exist. Check the spelling or enable the tool. |
| Warning label `Skill ... does not exist` | A skill name in the sub-agent file does not match any available skill. |
| Warning label `Sub-agent ... does not exist` | A nested sub-agent name does not match any available sub-agent. |
| Warning label `Memory block ... does not exist` | A memory block name does not match any existing memory block. |

If `agent-callsub` says the sub-agent is not available, check that the sub-agent is turned on for the calling agent and that its file is loaded without errors.

If the sub-agent starts but reports that it cannot find a skill or a memory block, check the names in its file. Missing names are reported as errors when the sub-agent is launched.

## If you are an agent

To create a sub-agent, write `AGENT.md` into `agents/<name>/` (or create `agents/<name>.md`) inside an addon source. Put the instructions in the markdown body and the resource lists in the frontmatter. After writing the file, the change is picked up when your current step ends; if you need the sub-agent in the same run, call `dass.addon.reload()` once from Lua after the last write. Then check the sub-agent with `addon-search` and `addon-info`, and call it with `agent-callsub`.

The complete file format and field rules are described in [Authoring sub-agents](../authoring/sub-agents.md).

## See also

- [Addons](../addons.md) - what addons are and how to configure them.
- [Addon packs](packs.md) - where sub-agent files are found.
- [Skills](skills.md) - reusable procedures for the assistant.
- [Tools](tools.md) - scriptable tools the model can call.
- [Slash commands](commands.md) - commands you type in the chat, including `/agent:<name>`.
- [Authoring sub-agents](../authoring/sub-agents.md) - how to write a sub-agent file.
