---
order: 110
description: "Common frontmatter fields shared by every dASS addon: name, description, title, display-name, display-description, category, tags, icon, order, aliases, enabled, visibility, localization of display fields, metadata and params-schema."
tags: [frontmatter, addon fields, common fields, params-schema, name, description, tags, icon, order, aliases, visibility, localization, locale, display-name, display-description]
---
# Common frontmatter fields

Every addon file starts with a settings block called **frontmatter**. It uses the YAML format and contains fields that describe the addon and change how it behaves.

For markdown addons (skills, sub-agents, help pages) the block is written between two lines of `---`:

```markdown
---
name: release-notes
description: Prepare release notes from the git history of the current working directory.
---
```

For scriptable addons the block is written inside a comment of the script language, so the file remains a valid script:

| Language | Frontmatter markers | Example start |
|---|---|---|
| Lua (AsyncLua) | `--[[` ... `]]` | `--[[` on the first line, `]]` after the last field |
| Python | `"""` ... `"""` | `"""` on the first line |
| Bash, PowerShell | lines with `#` before `---` | `#---` |
| Batch | lines with `REM ` before `---` | `REM ---` |

Inside the block the fields are ordinary YAML. For scriptable addons the frontmatter is required: a tool, command, prompt context or hook without it does not load.

This page lists the fields that every addon kind understands. Fields that belong to a single kind are on that kind's authoring page: [skills](skills.md), [sub-agents](sub-agents.md), [tools](tools.md), [commands](commands.md).

## Identity and display

| Field | What it means |
|---|---|
| `name` | The addon identity. For skills and sub-agents it must match the folder name (or the file name when the single-file form is used). For tools, commands and other file-based addons, the file name without the extension is the name. Use only lowercase Latin letters, digits and single hyphens, no leading, trailing or doubled hyphens, up to 64 characters. |
| `description` | A short text that tells the user and the model what the addon is for. The model reads it when deciding whether to use the addon, the interface shows it on the card, and addon search uses it. Write a complete sentence; describe both what the addon does and when to use it. |
| `title`, `display-name` | A human-friendly name shown in the interface instead of the technical `name`. Both are localized display strings; if both are present, `display-name` is used. |
| `display-description` | A human-friendly description shown in the interface on the card instead of the plain `description`. Localized the same way as `display-name`. |
| `category` | A category name used to group the addon in the interface (for example `Filesystem` or `Skills`). |
| `category-icon` | The icon shown for the category the addon belongs to: the group card of the category in an addon list and the category chip on the card. The value is an icon reference - see [Icons](../developers/icons.md). When several addons of one category declare different icons, the one declared by the most addons is shown; a tie goes to the first one declared. |
| `tags` | Words for search and filtering. Write them as a YAML list (`tags: [git, release]`) or as a single string separated by spaces. |
| `icon` | The icon shown on the addon card. The value is an icon reference: a Material Icons name such as `Cards` or `Wrench`, or `path:<svg path data>` for a custom glyph. An unknown name is not a diagnostic - the icon renders as the fallback glyph. See [Icons](../developers/icons.md). |
| `order` | A number that sorts addons in lists. Smaller values go first. |
| `aliases` | Alternative names for the addon. For commands they become alternative command tokens; for other kinds they help model search to find the addon. |

## Localizing the display fields

The display fields - `display-name`, `title`, `display-description` and `category` - accept either plain text or an inline map of locale code to text. The other fields (`name`, `description`, `tags`, ...) are plain strings and are not localized.

```yaml
display-name:
  iv: Release Notes
  ru-RU: Заметки о релизе
display-description:
  iv: Prepare release notes from the git history of the repository.
  ru-RU: Готовит заметки о релизе по истории git репозитория.
category: Git
```

A plain string is treated as a localization key: dASS looks the string up in its `.loc` files and shows the string itself when the key is not found. A map declares the translations inline and needs no `.loc` file at all:

- the keys are locale codes (`en`, `ru-RU`, ...); `iv` (or an empty key) is the invariant, language-neutral text;
- locale codes are matched case-insensitively, and a lookup tries the full code first, then its parent codes (`zh-Hans-CN` → `zh-Hans` → `zh`), then the invariant entry;
- when the current language has no entry, the invariant entry is used; a map without one falls back to its first non-empty entry (alphabetically first) and reports a non-fatal diagnostic;
- the same locale declared twice is a non-fatal diagnostic and the first spelling wins;
- a map with no non-empty text, or a value that is neither a string nor a map, is a diagnostic and the field is not applied.

## Default enablement and visibility

These fields set the defaults written in the file itself. In the interface you can still turn an addon on or off and change its visibility for an individual agent or chat, and the interface setting wins.

| Field | What it means |
|---|---|
| `enabled` | `true` or `false`: whether the addon is on by default. |
| `visibility` | How much of the addon is announced in the assistant's instructions: `visible` (listed in full), `name-announced` (only the name), `hidden` (not announced, still searchable), `adaptive` (depends on the prompt mode: the name is announced in the hybrid prompt mode and not in other modes). |
| `hidden` | An older boolean field. `hidden: true` behaves like `visibility: adaptive`; `hidden: false` behaves like `visibility: visible`. If both `visibility` and `hidden` are present, `visibility` wins. |

## Metadata

These fields describe the author and version of the addon. They are shown on the card; for a Lua script, `version` is also matched against dependency version restrictions (see [Authoring Lua scripts](lua-scripts.md)).

```yaml
compatibility: dASS
license: MIT
metadata:
  author: Your Name
  version: 1.0.0
```

- `compatibility` - a free-form compatibility note.
- `license` - the license name.
- `metadata` - a mapping with `author` and `version`; any other key in the mapping is kept as additional metadata.
- `tags` can also be used for search, see above.

## Parameters: `params-schema`

`params-schema` declares settings that a user can change on the addon's card in the **Parameters** block. It is available for scriptable addons (tools, commands, prompt contexts, hooks and Lua scripts). For skills and sub-agents the body must be a template (LLT), and parameters are declared as `params_schema` in the template metadata instead.

The values from the schema arrive in the script as the `params` variable. If no schema is declared, `params` does not exist at all (in Lua it is `nil`), so guard the access or declare a schema. An invalid schema does not prevent the addon from loading, but it produces a diagnostic and leaves the addon without parameters.

A schema is a mapping from a setting key to its description:

```yaml
params-schema:
  name:   { type: 'textbox/string', title: 'Name', placeholder: 'Your name', default: 'world' }
  tone:   { type: 'combobox/string', title: 'Tone', choices: ['formal', 'casual'], default: 'formal' }
  strict: { type: 'checkbox', title: 'Strict mode', default: true }
  count:  { type: 'slider/integer', title: 'Count', min: 1, max: 10, step: 1, default: 3 }
  tags:   { type: 'list', title: 'Tags', items: { type: 'textbox/string' } }
```

Element types:

| Element | Value types | Notes |
|---|---|---|
| `textbox` | `string`, `number` | `placeholder` is supported. |
| `slider` | `integer`, `number` | `min` and `max` are required; `step` defaults to `1` for an integer slider. |
| `combobox` | `string`, `boolean` | For a string combobox, `choices` lists the options and `isEditable: true` allows a custom value. For a boolean combobox, use `trueTitle` and `falseTitle`. |
| `checkbox` | none, `boolean` | A simple on/off switch. |
| `list` | none | Needs `items` with the element type of one item; `min` and `max` limit the number of items. |
| `object` | none | Needs `properties` with nested elements. |

Any element accepts `title` and `description`. Every setting can have a `default`.

How the values are read:

- **Lua**: `params` is a table, for example `params.name` or `params.tags[1]`. With `json-input: true` it is a JSON string the script decodes itself.
- **Python**: `params` is a dictionary. With `json-input: true` it is a JSON string.
- **PowerShell**: `params` is an object (`$params.name`).
- **Bash and Batch**: `params` is always JSON text.

The invocation arguments (`tool_args` / `command_args`) and the user settings (`params`) are separate; do not mix them.

## YAML rules that often cause problems

- **A `#` in a value of a `#`-prefixed frontmatter starts a comment.** In Bash and PowerShell frontmatter, the whole block is prefixed with `#`, so a `#` inside a value (for example in a description) cuts the text. Put the value in quotes or reword it.
- **`argument-schema` for a tool is a YAML string, not a YAML mapping.** Use a `|` block or a quoted line. A bare `{...}` is a YAML mapping and is ignored. (A command's `argument-schema` has its own format; see the commands page.)
- **Enum values accept kebab-case, snake_case or the plain name**, case-insensitively. For example, `name-announced`, `name_announced` and `NameAnnounced` all work.
- **Boolean fields accept `true` and `false`.** Do not write them in quotes as text.
- **YAML indentation matters.** Put nested lists and mappings with consistent indentation under their field.

## Diagnostics on the card

When a file cannot be read or a field is wrong, the addon card shows a diagnostic message. The most common ones:

| Message | What to check |
|---|---|
| Missing YAML / Missing Frontmatter | The file has no frontmatter block, or the block markers are wrong for the language. |
| Missing YAML Name / Missing YAML Description | `name` or `description` is missing in the frontmatter. |
| Missing Frontmatter Description | The frontmatter exists but `description` is missing. |
| Name/Directory Mismatch / Name/File Mismatch | The `name` field does not match the folder or file name. |
| Invalid Name Format | The name contains characters that are not allowed. |
| Invalid Parameter Schema | The `params-schema` block has errors, such as a slider without `min`/`max`, a list without `items` or an object without `properties`. |

## See also

- [Authoring addons](../authoring.md) - how to write and check addons.
- [Authoring skills](skills.md) - skill files.
- [Authoring sub-agents](sub-agents.md) - sub-agent files.
- [Authoring tools](tools.md) - tool files.
- [Authoring slash commands](commands.md) - command files.
