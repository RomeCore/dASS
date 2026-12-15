---
order: 30
description: "Skills are SKILL.md addons: reusable procedures the assistant sees by name and description and loads when needed, and that the user can invoke with /skill:<name>."
tags: [skill, skills, SKILL.md, procedure, instructions, addon-use, skill-load, addon]
---
# Skills

A **skill** is a reusable instruction set for the assistant, stored in a file named `SKILL.md`. Skills are useful when you explain the same procedure more than once - for example, how to prepare release notes, how to run tests in your project, or how to format a report.

You do not have to paste the whole procedure into every conversation. Instead, you place it in a skill file. The assistant sees the skill's name and short description in its instructions, and when a task matches that description it loads the full procedure and follows it.

## Where skill files live

A skill is a file in the `skills/` folder of an addon pack. There are two ways to place it:

- as a folder with a file named `SKILL.md` inside: `skills/<name>/SKILL.md` (the file can also be `SKILL.mdx`);
- or as a single file: `skills/<name>.md` (or `skills/<name>.mdx`).

If both forms exist for the same name, dASS uses the folder form. The skill name is the name of the folder or the file, and it must follow a few rules: lowercase Latin letters, digits and single hyphens, no leading, trailing or doubled hyphen, up to 64 characters. The `name` field inside the file must be the same as the folder or file name.

A skill file starts with a small settings block (frontmatter) between two lines of `---`, followed by the instructions themselves:

```markdown
---
name: release-notes
description: Prepare release notes from the git history of the current working directory.
---
# Release notes

1. Run `git log --oneline <last-tag>..HEAD`.
2. Group the commits into Added, Changed and Fixed.
3. Write one line per user-visible change.
```

The instructions can include any text and markdown, examples, commands and references to files next to the skill. If the skill is loaded from a folder, paths inside the skill are relative to that folder, and the assistant is told the folder path when the skill is loaded.

To find out where packs and their `skills/` folders are located, see [Addon packs](packs.md). For the full file format - every frontmatter field, argument hints and variables - see [Authoring skills](../authoring/skills.md).

## How a skill is used

There are three ways a skill can be used:

1. **The assistant sees it in its instructions.** A visible skill is listed in the skills section of the agent's instructions by its name and description. When a task matches the description, the assistant calls the `addon-use` tool and receives the full instructions.
2. **The assistant finds it through addon search.** The assistant can call `addon-search` to find a skill by name, description or tags, read more with `addon-info`, and then load it with `addon-use`.
3. **You invoke it with a command.** Type `/skill:<name> [arguments]` at the start of a message. dASS inserts the skill body into that message, so the assistant gets the full procedure immediately. A small label on the message shows that the skill was used. Arguments you type after the command become available to the skill as variables (for example `$ARGUMENTS`); the complete list is on the [Authoring skills](../authoring/skills.md) page.

### Visibility and enabling

On the agent's card, a skill has a **Visibility** setting:

- **Listed in full** - the assistant sees the name and description; depending on the skill's injection mode, the body may be included as well;
- **Announced by name** - only the skill name is mentioned in the instructions;
- **Depending on the prompt mode** - the skill is announced by name when the agent uses the hybrid prompt mode, and is not mentioned in other prompt modes;
- **Not announced** - the skill is not mentioned in the instructions at all. The assistant can still find it with addon search (unless the skill's settings forbid the model from invoking it).

If you turn the skill off for an agent, that agent does not see it, does not find it in addon search and cannot load it.

## Configuring skills in the interface

Open **Chat settings → Addons → Skills** to see every skill that dASS has found. Here you can:

- search skills by name, description or tag and group the list by pack or by category;
- open the skill file in your editor, show it in the file explorer or delete it;
- press **Create** to create a new skill: enter a name, and dASS creates the file `%LOCALAPPDATA%\.llmassist\skills\<name>\SKILL.md` with a template and opens it for editing.

The cards on this page only show the skill. The switches that decide whether a skill is used belong to each agent. Open **Chat settings → <agent name> → Skills** to change them:

- **Enabled** - turns the skill on or off for this agent;
- **Visibility** - chooses one of the four visibility options described above;
- **Injection** - chooses `Name and description`, `Full body` or `Full body, activated (experimental)`: whether the assistant sees only the name and description or also the skill body right away (the last option is experimental);
- **Parameters** - appears for template skills that declare parameters;
- the switch at the top of the page turns the whole skills category on or off for the agent.

The inheritance selector on the page chooses whether these settings come from the application, the chat profile or the agent itself.

If your skill files live in an unusual folder, you can connect that folder in **Chat settings → Addons → Additional Sources per Type → Skills**.

## If a skill does not load or does not work

When dASS cannot read or understand a skill file, the skill still appears in the list, but its card shows a diagnostic message, and agents are not offered this skill. Open the card to read the message and fix the file.

The most common messages are:

| Message | What to do |
|---|---|
| Missing YAML, Missing YAML Name, Missing YAML Description | The file does not have a frontmatter block or some of its fields. Add the `---` block at the top of the file and fill in `name` and `description`. |
| Name/Directory Mismatch | The `name` in the frontmatter is not the same as the folder name (or the file name in the single-file form). Rename the folder or the file, or change `name`. |
| Invalid Name Format | The skill name contains characters that are not allowed. Use lowercase Latin letters, digits and single hyphens; remove leading, trailing and doubled hyphens. |
| Invalid Argument Hint | The argument hint is written incorrectly. Fix the brackets and escaping, or write plain text instead. |

If the skill card has no problem, but `addon-use` says the skill was not found, check that the skill is turned on for the current agent and that the model is not forbidden from invoking it in the skill's settings.

## If you are an agent

To create a skill, place `SKILL.md` into `skills/<name>/` (or create `skills/<name>.md`) inside an addon source: `.agents/` in the working directory for a project skill, `.llmassist/packs/<pack>/` for a pack, or `%LOCALAPPDATA%\.llmassist/` for a skill available on the whole machine.

Make sure `name` matches the folder or file name and write a clear `description` so the skill can be found. After writing the file, the change is picked up when your current step ends; if you need the skill in the same run, call `dass.addon.reload()` once from Lua after the last write. Then check the skill with `addon-search` and read it with `addon-info`.

The complete file format, argument hints and variables are described in [Authoring skills](../authoring/skills.md).

## See also

- [Addons](../addons.md) - what addons are and how to configure them.
- [Addon packs](packs.md) - where skill files are found.
- [Sub-agents](sub-agents.md) - predefined specialist agents.
- [Slash commands](commands.md) - commands you type in the chat.
- [Authoring skills](../authoring/skills.md) - how to write a skill file.
