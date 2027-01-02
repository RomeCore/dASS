---
order: 120
description: "Authoring skills: SKILL.md file format, injection modes, argument-hint syntax, variables in skill bodies, template skills and common mistakes."
tags: [authoring skill, skill file, SKILL.md, frontmatter, injection-mode, argument-hint, addon-use, skill-load, variables, skill authoring]
---
# Authoring skills

This page is the complete contract for a skill file. For what a skill is and how it behaves in the interface, see [Skills](../addons/skills.md).

## File and name

A skill lives in the `skills/` folder of an addon pack in one of two forms:

- a folder with a fixed file inside: `skills/<name>/SKILL.md` (or `SKILL.mdx`);
- a single file: `skills/<name>.md` (or `.mdx`).

If both forms exist for the same name, the folder form is used. The skill name is the folder or file name and must follow these rules: lowercase Latin letters, digits and hyphens, up to 64 characters, no leading or trailing hyphen, no two hyphens in a row. The `name` field in frontmatter must equal the folder or file name.

The file is markdown with a frontmatter block between two lines of `---`:

```markdown
---
name: release-notes
description: Prepare release notes from the git history of the current working directory.
---
# Release notes

Run `git log --oneline <last-tag>..HEAD`, group the commits into Added, Changed and Fixed
and write one line per user-visible change.
```

## Fields

Common fields (`title`/`display-name`, `category`, `tags`, `icon`, `order`, `aliases`, `enabled`, `visibility`) are described in [Common frontmatter fields](frontmatter.md). A skill adds these fields:

| Field | Values | What it does |
|---|---|---|
| `name` | text | The skill name. Must match the folder or file name. |
| `description` | text | Shown to the model in the skills section and used by addon search. The model decides from it whether to load the skill, so write both what the skill does and when to use it. |
| `injection-mode` | `default` / `full` / `full-activated` | `default` - only the name and description are announced; the model loads the body with `addon-use` when needed. `full` - the full body is included in the instructions as reference material. `full-activated` - the full body is included and the model is told to follow this skill as its current behaviour (experimental). |
| `disable-model-invocation` | `true` / `false` (default `false`) | When `true`, the skill is not offered to the model by `addon-search` and cannot be loaded with `addon-use`. The user can still run it with `/skill:<name>` if `user-invocable` is true. |
| `user-invocable` | `true` (default) / `false` | When `true`, the `/skill:<name>` command is created for the skill. Set it to `false` for a skill that only the assistant should use. |
| `argument-hint` | bracketed hint | Describes the arguments accepted by `/skill:<name>`. The hint is used for completion and to validate the command's arguments. |
| `allowed-tools`, `available-tools`, `disallowed-tools` | comma-separated string or YAML list of tool names | Shown on the skill card as information about the tools the skill expects. They do not enable or disable tools for the agent; configure the agent's toolset in the Tools settings. |

## Body and variables

The markdown text after the closing `---` is the skill body. It becomes the instructions returned by `addon-use` or inserted by `/skill:<name>`. If the skill was loaded from a folder, dASS adds a note to the body saying that relative paths in the skill are based on the skill's folder.

When a skill body is inserted by the `/skill:<name>` command, variables are replaced with the command's arguments and the skill's identity:

| Variable | Value |
|---|---|
| `$ARGUMENTS` | Everything the user typed after the command as one raw string. |
| `$REST` | The rest positional arguments (the text beyond the declared positional arguments). |
| `$1`, `$2`, ... or the names declared by `argument-hint` | Individual positional arguments. If the body contains `$0`, argument numbering becomes zero-based; otherwise it is one-based. |
| `$SKILL_DIR`, `$CLAUDE_SKILL_DIR` | The folder that contains the skill file. |
| `$SKILL_NAME` | The skill name. |
| `$NAME` | Environment variable `NAME` of the process. |

An unknown variable is left in the text exactly as written; dASS does not remove it. Variables inside inline code (`` `...` ``) and fenced code blocks (```` ```...``` ````) are not expanded.

## `argument-hint` syntax

The hint is a list of bracketed arguments. Whitespace between brackets is optional:

- `<name>` - a required positional argument;
- `[name]` - an optional positional argument;
- `[name...]` - a rest argument that takes the remaining text;
- `[name:$a|b]` - a choice; the user can pick one of the listed values, and the value is checked strictly;
- `[name:%description]` - a human-readable description for the argument.

The parts can be combined inside one pair of brackets: `[name:$a|b...:%description]` declares a rest argument with the choices `a`, `b` and the description. Characters `]`, `>`, `|`, `:`, `%`, `$` and `\` are escaped with a backslash. A required rest argument (`<name...>`) and a second rest argument are not allowed. Named `key=value` arguments cannot be expressed in the hint; use a command's structured `argument-schema` for those (see [Authoring slash commands](commands.md)).

If `argument-hint` is empty, the command gets one free-form rest argument called `arguments`. If the hint does not start with `<` or `[`, it is treated as free-form text and becomes the rest argument description. If it starts with a bracket but does not parse, dASS reports an `Invalid Argument Hint` diagnostic and falls back to the free-form rest argument.

## Template skills

Skills can also be created from templates in the prompt manager. Such a skill appears in the same list with source **Template**. Its body is an LLT template, which allows parameterization:

- declare parameters with `params_schema` in the template's `@metadata` block;
- read them in the body as `@params.<key>`;
- the parameter values are edited on the card in the **Parameters** block.

A plain `SKILL.md` file does not use `params_schema`; the `params` engine is for scriptable addons (see [Common frontmatter fields](frontmatter.md)).

## Checking and common mistakes

After editing the file, save it. The change is picked up without a restart (or at the end of the assistant's current step if the assistant wrote the file). Check the card in **Chat settings → Addons → Skills** for diagnostics, then try `/skill:<name>` in the chat, or ask the assistant to find and load the skill.

For a diagnostic view of a written addon, call `addon-info` with the addon name: it says explicitly when the addon is absent from the addon set (a disabled pack or a file outside the scanned folders), when it has a fatal diagnostic, and when it is disabled for the agent - and it shows the addon's diagnostics, fatal or not.

Common problems:

- **`name` does not match the folder or file.** The card shows `Name/Directory Mismatch`; the skill is not used.
- **No frontmatter or no `description`.** The card shows a diagnostic; add the `---` block with `name` and `description`.
- **Name contains invalid characters.** Use lowercase Latin letters, digits and single hyphens.
- **`argument-hint` starts with a bracket but does not parse.** Fix the brackets or escaping, or use plain text.
- **The skill works in the model's instructions but not as a command.** Check `user-invocable: false`; the command is not created in that case.
- **The model cannot find the skill.** Check `disable-model-invocation` and the agent's visibility setting for the skill.

## See also

- [Skills](../addons/skills.md) - what a skill is and how to use and configure it.
- [Common frontmatter fields](frontmatter.md) - fields shared by all addons.
- [Authoring addons](../authoring.md) - where addon files go and how to check them.
