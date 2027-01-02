---
order: 170
description: "Authoring LLT prompt-part templates: templates/*.llt files, @template and @metadata, component/slot/skill/sub-agent types, guid and strid, LLT syntax, params_schema, localization and common pitfalls."
tags: [authoring template, template file, llt, prompt part, metadata, guid, strid, params_schema, localization, component, slot]
---
# Authoring templates

This page is the complete contract for an LLT prompt-part template file. For what templates are and how they are used in the interface, see [Templates](../addons/templates.md).

A prompt-part template is a text template written in **LLT** (the template language of the prompt library) that declares itself as one of four part types through its metadata: a **component**, a **slot**, a **skill** or a **sub-agent**.

## File and location

Templates live in the `templates/` folder of an addon source as flat `.llt` files:

- `templates/<name>.llt` - a subfolder per template is not supported; the file name is free-form and does not have to match any identifier.
- One file may contain several `@template` blocks; each block becomes a separate template.
- A parse error in the file makes the whole file invalid - every template in it disappears from the lists.
- The file is discovered in the same addon sources as other kinds (`.agents/`, `.llmassist/packs/<pack>/`, `%LOCALAPPDATA%\.llmassist/`); see [Addon packs](../addons/packs.md).

## Structure of a template

A template block starts with a header, then an optional `@metadata` block, then the body:

```llt
@template git_hints
{
	@metadata
	{
		guid: 'fb6c9a5d-8e2b-4f1a-a7b3-e0b1c2d3e4f5',
		lang: 'en-US',
		type: 'component',
		title: 'Git hints',
		category: 'tools',
		description: 'Tells the assistant that git can be used through shell commands.'
	}
	You can use Git commands to interact with version control.
}
```

- `@template <id>` - the template header. The `id` is the template identifier used to reference the template in LLT (`@render 'id'`) and to search the library.
- `@metadata { ... }` - constants only. No expressions or variables are allowed inside it.
- The body after `@metadata` is the text the part renders to. For prompt parts the body must be a **text** template (`@template`), not a `@messages template`: the render result is a string. `@messages template` inside a part body renders a message list and is not valid for a part.

The body renders as a string; the text it produces is what the part contributes to the prompt.

## Metadata contract

| Key | Required for | Value | Behaviour |
|---|---|---|---|
| `type` | all | `'component'`, `'slot'`, `'skill'`, `'sub-agent'` | Chooses which kind of prompt part the template becomes. A type that does not match any manager leaves the template only in the library and it does not become a part. |
| `guid` | `component`, `slot` | UUID string | The identity of the part and its localization key. Missing or invalid is fatal for components and slots. |
| `strid` | `skill`, `sub-agent` | slug string | The identity of the part. Missing is fatal for skills and sub-agents. |
| `title` | - | string | Display name shown in the interface. Falls back to the template id. |
| `description` | `skill`, `sub-agent` | string | Fatal if empty for a skill/sub-agent. For those kinds it is the model's selection criterion: write it as "when to use". |
| `category` | - | string | Grouping in the interface. |
| `lang` | - | locale (`'en-US'`, `'ru-RU'`, `'iv'`) | Without it the part gets a non-fatal diagnostic and its language becomes invariant. |
| `localized_for` | translations | source locale | Links a translated template to its original language. |
| `slot` | `type: 'slot'` | `'system'`, `'persona'`, `'specialization'` | Anything else or empty is fatal. |
| `params_schema` | - | object | Declares user-editable parameters; read in the body as `@params.<key>`. See [Common frontmatter fields](frontmatter.md) for the schema element types. |

Values in `@metadata` are constants: keys go without quotes, string values in single quotes. Keys recognized beside the above (`lang`, `model`, `model_family`, `version`) are available for filtering and metadata; any other key is kept as additional metadata.

## LLT syntax reference

### Statements

| Construct | Syntax |
|---|---|
| Condition | `@if cond { ... } else if cond { ... } else { ... }` |
| Loop | `@foreach item in items { ... }` (the loop variable does not leak outside) |
| While loop | `@while cond { ... }` |
| Local variable | `@let x = expr` (lexical scope) |
| Assignment | `@x = expr` (to an existing variable) |
| Template insertion | `@render 'other_id'`, `@render 'other_id' with expr` |
| Output | `@expr`, `@(expr)`, `@expr:'format'` |
| Comments | `@/ to end of line`, `@* block *@` |
| Escapes | `@@` becomes `@`, `{{` becomes `{`, `}}` becomes `}` |
| Raw text | wrap a fragment in five backticks (a line of five backticks before and after); everything inside is emitted literally, without evaluating escapes or expressions |

### Expressions

```llt
@name                      @/ property of the root context; throws if the property is absent
@if ?name { ... }          @/ safe access: null instead of an error (for output use @(name ?? ''))
@if user ?: 'name' { ... } @/ "has property" operator: distinguishes absent from null
@a.b.c   @a?.b             @/ chains and safe navigation
@a[expr]   @a?[expr]       @/ indexing
@a.method(args)   @func(args)
@#items                    @/ length (unary #)
@(price * count)           @/ binary expressions - MUST be parenthesized
@(nick ?? 'Anon')          @/ null OR absent
@(flag ? 'yes' : 'no')     @/ ternary
```

Literals: numbers (`42`, `3.14`, `-7`), strings (`'...'`, `"..."`), `true`/`false`/`null`, arrays `[1, 2, 3]`, objects `{ name: 'Fish', qty: 5 }`. Precedence: `* / %`, `+ -`, comparisons, `?:` (has), `== !=`, `&&`, `||`, `??`, ternary.

Built-in functions: `type(x)`, `length(x)`, `strcat(a, b, ...)`, `substr(s, start, len)`. dASS additionally provides `fileExists(path)`, `directoryExists(path)`, `readFile(path)`, `listFiles(dir)`, `listDirectories(dir)` (bounded by working-directory permissions).

### Rendering and indentation

- Leading indentation is normalized by block depth (one indentation level per block; inner relative indentation is preserved).
- Empty lines at block boundaries are trimmed.
- Lines containing only `@/`, `@* *@`, `@let` and assignments are removed entirely.
- Do not mix tabs and spaces.

## What each type becomes

- **`component`** - a selectable block appended to the agent's system prompt; components are shown in the Prompt library and in the components checklist, grouped by `category`.
- **`slot`** - a replacement for one of the three main prompt slots, chosen by `slot`: `system` (the base system prompt), `persona` or `specialization`. The agent settings offer template slots in the drop-down for each slot next to the option of writing custom text.
- **`skill`** - a skill whose body is this LLT template. It appears in **Skills** with source **Template**, identified by `strid`, and is invoked/loaded like a file skill.
- **`sub-agent`** - a sub-agent whose instructions are this LLT template. It appears in **Sub-Agents** with source **Template**, identified by `strid`.

For the same part (same `guid` for components/slots, same `strid` for skills/sub-agents), several variants may exist - different languages and different sources. The best one is chosen first by language (preferred prompt language or interface language, falling back to invariant), then by source priority:

**Working directory (highest) > Configuration > User profile > Built-in (lowest).**

## Localization

A translation is a separate `.llt` file with the same `guid` or `strid`, its own `lang: '<target>'` and `localized_for: '<source>'`:

```llt
@template git_hints_ru
{
	@metadata
	{
		guid: 'fb6c9a5d-8e2b-4f1a-a7b3-e0b1c2d3e4f5',
		lang: 'ru-RU',
		localized_for: 'en-US',
		type: 'component',
		title: 'Подсказки по git'
	}
	@/ the body can be left empty when only metadata is translated
}
```

A localized file may override only the metadata (title, description), or also carry its own body. Do not change `guid`/`strid` when creating a translation or editing an existing part - they are the part's identity and the key stored in settings.

## Parameters

A template can declare user-editable parameters with `params_schema` in `@metadata` and read them in the body as `@params.<key>`:

```llt
@template my_system_slot
{
	@metadata
	{
		guid: '3a4b5c6d-7e8f-9a0b-1c2d-3e4f5a6b7c8d',
		lang: 'en-US',
		type: 'slot',
		slot: 'system',
		title: 'Test parameters',
		params_schema: {
			name: {
				type: 'textbox/string',
				placeholder: 'Your name'
			},
			combo: {
				type: 'combobox/string',
				choices: [ 'Man', 'Woman', 'Combat helicopter' ]
			}
		}
	}
	Alright, this is a system prompt test with parameters!
	Name: @params.name
	Generic: @params.combo
}
```

The parameter schema element types and their fields are described in [Common frontmatter fields](frontmatter.md). In template metadata the schema uses the same object format (element type, `title`, `description`, `default`, `choices`, `min`, `max`, `step`, `items`, `properties`).

## Template parameters: `params_schema` in template vs `params-schema` in addon files

- **LLT templates** (components, slots, template skills and sub-agents) declare parameters as `params_schema` inside `@metadata`.
- **Scriptable addons** (tools, commands, contexts, hooks, Lua scripts) declare them as `params-schema` in their frontmatter.

They do not mix: a plain `SKILL.md` file uses frontmatter, a template skill uses `@metadata` + `@params`.

## Examples

### Component

```llt
@template git_hints
{
	@metadata
	{
		guid: 'fb6c9a5d-8e2b-4f1a-a7b3-e0b1c2d3e4f5',
		lang: 'en-US',
		type: 'component',
		title: 'Git hints'
	}
	You can use Git commands to interact with a version control system.
	Use `execute-shell` for running shell commands, such as:
	```shell
	git status -s
	```
}
```

### Skill

```llt
@template my_skill
{
	@metadata
	{
		strid: 'my-skill',
		lang: 'en-US',
		type: 'skill',
		title: 'My skill',
		description: 'Use when the user asks to audit widget configuration files.'
	}
	# My skill

	1. Find the widget configs.
	2. Check them against the schema.
	3. Change nothing without confirmation.
}
```

### Sub-agent

```llt
@template my_sub_agent
{
	@metadata
	{
		strid: 'my-sub-agent',
		lang: 'en-US',
		type: 'sub-agent',
		title: 'My sub-agent',
		description: 'Runs once to summarize a diff and list risky changes.',
		params_schema: {
			target: { type: 'textbox/string', title: 'Target', default: 'HEAD' },
			diff:   { type: 'textbox/string', title: 'Diff', isMultiline: true }
		}
	}
	You analyze a diff and report risky changes.

	Target: @params.target

	Diff:
	@params.diff
}
```

## Checking and common mistakes

After editing the file, save it. The change is picked up without a restart (or at the end of the assistant's current step if the assistant wrote the file; `dass.addon.reload()` picks it up immediately inside the same run). Check the part in the agent's **Prompts** library, or as a skill/sub-agent card when the type is `skill`/`sub-agent`. The card shows diagnostic chips for metadata problems and a details toggle with the template source.

For a diagnostic view of a written addon, call `addon-info` with the addon name: it says explicitly when the addon is absent from the addon set (a disabled pack or a file outside the scanned folders), when it has a fatal diagnostic, and when it is disabled for the agent - and it shows the addon's diagnostics, fatal or not.

Common mistakes:

1. **Literal `@`, `{`, `}` in text.** The most common source of breakage - a prompt that talks about markdown mentions, JSON or code with braces. Escape them as `@@`, `{{`, `}}` or wrap the fragment in five backticks. A raw block is literal text: an `@expr` inside it is printed as-is, not evaluated. A value inserted with `@expr` is not re-parsed, so it needs no escaping. `@@@name` prints a literal `@` plus an expression - handy for mentions like `@Coder`.
2. **Unparenthesized expressions.** `@`-output accepts only simple expressions; write `@(a + b)`, `@(x ?? y)`, `@(cond ? a : b)`.
3. **Absent property throws.** A plain `name` on an absent property throws; use `?name`, `a?.b` or `??` for possibly missing values. `?:` distinguishes absent from null.
4. **Reusing identity.** Do not reuse `guid`/`strid` for different parts and do not change them for existing ones - they are the localization key and the settings key.
5. **Renaming the template id.** The id in `@template <id>` is also a public identifier; renaming breaks `@render 'id'` references.
6. **A human description for a skill/sub-agent.** For `skill` and `sub-agent` the `description` is the model's selection trigger; phrase it as "Use when ...".
7. **`type: 'slider'`.** The slider type is obsolete; use a system component with `params_schema` instead.
8. **`@messages template` in a part body.** A prompt part body must be a text template; a message template renders a message list and yields unusable output.
9. **Broken file loses everything.** A single parse error in a `.llt` file hides every template in it; keep one block per file when experimenting.
10. **A missing `lang`.** The part still loads but gets a diagnostic and becomes invariant.

## See also

- [Templates](../addons/templates.md) - what templates are and how to use and configure them.
- [Common frontmatter fields](frontmatter.md) - the parameter schema element types shared with scriptable addons.
- [Authoring skills](skills.md) - file-based skills.
- [Authoring sub-agents](sub-agents.md) - file-based sub-agents.
- [Authoring addons](../authoring.md) - where addon files go and how to check them.
