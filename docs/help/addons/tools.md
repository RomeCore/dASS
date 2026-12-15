---
order: 50
description: "Tools are capabilities the model can call. Addon tools are single files in a pack's tools/ folder written in Lua, Python, Bash, PowerShell or Batch."
tags: [tool, tools, scriptable tool, tools/, lua tool, python tool, addon]
---
# Tools

A **tool** is a capability the model can call: the model sends a tool name with arguments, and the tool returns a result. For example, when you ask the assistant to read a file, the model calls the `fs-read_entry` tool; when it searches the web, it calls `web-search`.

dASS gets tools from several places:

- **built-in tools** that ship with the application;
- **MCP servers** that you configure in the chat;
- **ad-hoc scripts** created for a single task;
- **scriptable tools**, which are addon files in the `tools/` folder of an addon pack.

This page is about scriptable tools. A scriptable tool is useful when the built-in tools are not enough: for example, when you want a tool that counts files with a special condition, calls your own script, or collects information from a local service.

## Where tool files live

A scriptable tool is always a single file in `tools/<name>.<ext>` inside an addon pack. The extension tells dASS which language the script is written in, and the tool name is the file name without the extension. For example, `tools/count-files.lua` defines a tool named `count-files`.

The languages are:

- `.lua` and `.alua` - Lua on **AsyncLua** (an extended Lua with `async`/`await` support), works on every build;
- `.py` - Python, Desktop build;
- `.sh` - Bash, Desktop build (Git Bash on Windows);
- `.ps1` - PowerShell, Desktop build (`pwsh` 7 or Windows PowerShell 5.1);
- `.bat` and `.cmd` - Batch, Windows only.

A minimal Lua tool looks like this:

```lua
--[[
description: Counts the entries of a directory and reports how many there are.
argument-schema: |
  {"type":"object","properties":{"path":{"type":"string","description":"Directory to count","main":true}},"required":["path"]}
behaviours:
  - directory-read
--]]
local count = #fs.list(tool_args.path)
print(("%d entries"):format(count))
```

The block between `--[[` and `]]` is the frontmatter: the settings that tell dASS and the model what the tool does. The code after it is the tool's body. To find out where packs and their `tools/` folders are located, see [Addon packs](packs.md). For the full file format - every frontmatter field, argument schemas, languages and the body contract - see [Authoring tools](../authoring/tools.md).

## How tools are used

**By the model.** A visible tool is offered to the agent with its description and argument list. When the model calls it, dASS checks the confirmation rules. If confirmation is needed, a card appears in the chat with the arguments and a preview; you can approve or reject the call, and choose whether to remember the decision (**Don't remember**, **For this session**, **For this task**, **Always**).

The agent's **Behaviour policy** decides which kinds of tool actions happen automatically, which ask for confirmation and which are not allowed. The check uses what the call would actually do: for example, deleting a file that does not exist changes nothing and does not ask for confirmation. Each tool card can also have its own approval level and matching rules.

**Hidden tools.** A tool with **Visibility: Not announced** is not included in the agent's tool list. The assistant can still find it with `addon-search`, read its arguments with `addon-info`, and call it by name after finding it.

**By the user.** You can call any tool from the chat with:

```
/tool:count-files path=src
```

The tool runs without confirmation, attaches its card to your message, and does not start a reply from the assistant. Any tool available in the chat can be used this way, even one that no agent has enabled.

## Configuring tools in the interface

Open **Chat settings → Addons → Tools** to see every tool dASS has found: built-in tools, tools from MCP servers and scriptable tools. Here you can search by name, description or tag, group the list, read a tool's source, description and arguments. The switches that enable tools belong to each agent.

Open **Chat settings → <agent name> → Tools** to configure the tools of a specific agent:

- turn each tool on or off and choose its **Visibility**;
- adjust the **Behaviour policy** categories for automatic approval and blocking;
- set the default **Approval level** for tools you have not changed individually;
- choose a shared or custom toolset, and adjust advisor settings;
- open the card of a single tool to change its approval level, matching rules and **Parameters**;
- turn the whole tools category on or off for the agent.

If your tool files are in an unusual folder, connect that folder in **Chat settings → Addons → Additional Sources per Type → Tools**.

## If a tool does not work

If dASS cannot read a tool file, the tool still appears in the list with a message on its card, but it is not offered to agents until the file is fixed.

| Message or problem | What to do |
|---|---|
| Invalid extension / nothing loads | The file extension belongs to a language that is not available in this build. For example, `.bat` works only on Windows, and Python or shell tools require the Desktop build. |
| Invalid JSON Schema / empty arguments | The tool's argument schema is written incorrectly. See [Authoring tools](../authoring/tools.md). |
| Invalid Parameter Schema | The parameter schema on the card contains an error. The tool still loads but has no parameters. |
| `json-output` or `run-terminal` refused on a `.lua` tool | Lua tools do not have a terminal or a separate output stream. Remove the field or use another language. |
| `run-terminal` together with `json-output` | These options cannot be combined: a terminal does not have a separate output to parse. |
| `json-input: false` refused for Bash or Batch | Bash and Batch always receive JSON text. Remove the field or use `auto` or `true`. |
| The tool is missing from the agent's list | The tool is turned off or hidden for that agent, or its file has a problem. Check the card message. |

## If you are an agent

To create a tool, write `tools/<name>.<ext>` in an addon source. Lua (AsyncLua) is the preferred language because it works in every build and can use the application API. After writing the file, the change is picked up when your current step ends; if you need the tool in the same run, call `dass.addon.reload()` once from Lua after the last write. Then check that the tool appears in `addon-search` and read its arguments with `addon-info`, and call it by name.

The complete file format, argument schema and body contract are described in [Authoring tools](../authoring/tools.md).

## See also

- [Addons](../addons.md) - what addons are and how to configure them.
- [Addon packs](packs.md) - where tool files are found.
- [Slash commands](commands.md) - how `/tool:<name>` works.
- [Skills](skills.md) - reusable procedures for the assistant.
- [Authoring tools](../authoring/tools.md) - how to write a tool file.
