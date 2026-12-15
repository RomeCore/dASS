---
order: 80
description: "Templates are LLT prompt parts stored in addon packs: components, system prompt, persona and specialization slots, and template-based skills and sub-agents that can be selected and parameterized in agent settings."
tags: [template, templates, prompt template, prompt part, llt, component, slot, persona, specialization, addon]
---
# Templates

A **template** is a reusable piece of prompt text written in the **LLT** template language and stored in the `templates/` folder of an addon pack. Templates let you build the assistant's prompt from named, reusable parts instead of typing everything by hand for every agent.

Depending on the `type` declared in the template, a template becomes one of these prompt parts:

- **Component** - a block of instructions appended to the system prompt. You can enable several components for an agent, and you can group them by category.
- **Slot** - a replacement for one of the three main slots of the prompt: the **system prompt**, the **persona** or the **specialization**. For each slot an agent can use either its own custom text or one of the available template slots.
- **Skill** - a skill whose body is an LLT template. It appears in **Skills** with source **Template** and behaves like any other skill.
- **Sub-agent** - a sub-agent whose instructions are an LLT template. It appears in **Sub-Agents** with source **Template** and behaves like any other sub-agent.

Templates are also where prompt **parameters** come from: a template can declare settings in its metadata, and the agent settings show an editor for them.

## Where template files live

Templates are files with the `.llt` extension in the `templates/` folder of an addon pack:

- `templates/<name>.llt` - the files are stored flat; a subfolder per template is not used.
- One file may contain several `@template` blocks, so one `.llt` file can define several components, slots, skills or sub-agents at once.

Unlike skills and sub-agents, a template file name is free-form and does not have to match any internal identifier - choose a meaningful name. If a file has a syntax error, the whole file becomes a broken entry and every template in it disappears from the lists.

To find out where packs and their `templates/` folders are located, see [Addon packs](packs.md). For the complete LLT syntax and metadata contract, see [Authoring templates](../authoring/templates.md).

A minimal LLT template looks like this:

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
	You can use Git commands to interact with version control.
}
```

The `@metadata` block is the template's settings block: it says what kind of prompt part this is, its title, language and other properties. The text after it is the content of the part.

## How templates are used in the interface

### In agent prompt settings

Open **Chat settings → <agent name> → Prompts**. This page is the place where templates are chosen for an agent:

- **Prompt library** - a searchable list of available prompt parts with a type filter (**All types**, **System**, **Persona**, **Specialization**, **Component**). Search matches by name, description and category; clicking a category chip on a card filters by that category.
- **System prompt**, **Persona** and **Specialization** sections - each has a choice between writing custom text and picking one of the available template slots from a drop-down list. A slot that declares parameters shows the **Parameters** editor under the selector.
- **Additional components** - a checklist of components grouped by category. Check the components you want appended to the agent's system prompt.
- **System prompt preview** - shows what the agent's system prompt will look like, with its sections and an estimate of tokens.

Each card shows the part's name, description, kind, category, language, source and any diagnostic chips; the details toggle shows the template body and metadata. Parts with a parameter schema get a parameter toggle that opens the editor.

Every section (system prompt, components, persona, specialization) has its own inheritance selector, so the choice can come from the application, the chat profile or the agent itself.

### Template skills and sub-agents

A template with `type: 'skill'` appears on **Chat settings → Addons → Skills** as a card with source **Template**, and a template with `type: 'sub-agent'` appears on **Chat settings → Addons → Sub-Agents**. They are configured, enabled and invoked exactly like file skills and sub-agents; their parameters are edited in the card's **Parameters** block. Their bodies are rendered from the LLT template with those parameters.

### Language and overrides

A template declares its language in the `lang` metadata. For the same part (same `guid` for components/slots, same `strid` for skills/sub-agents), the interface picks the variant in the preferred prompt language (or the interface language), falls back to the invariant version, and prefers a template from the working directory over a user-profile template over a built-in one.

A translation is a separate `.llt` file with the same identity, its own `lang` and `localized_for` pointing to the source language. If a template has no `lang`, the part still loads but gets a diagnostic and is treated as invariant.

## If a template does not work

- **The part does not appear in the Prompt library.** Check `type` (`component`, `slot`, `skill` or `sub-agent`), the `guid` (required for a component and a slot) or `strid` (required for a skill and a sub-agent), and that the file parses. A broken file loses all of its templates.
- **The card shows a diagnostic chip.** Typical messages are missing GUID, invalid GUID, missing string id, invalid slot kind, missing description (required for skills and sub-agents), missing language, invalid parameter schema. Open the details toggle or hover the chip to read what to fix.
- **The part is shown as Broken.** A fatal metadata error makes the part unusable until the template file is fixed.
- **The template exists but `@metadata` values seem ignored.** Expressions and variables are not allowed inside `@metadata`; every value must be a constant.
- **Literal text with `@`, `{` or `}` breaks the template.** Escape them as `@@`, `{{` and `}}`, or wrap the fragment in a raw block of five backticks.

The full reference with every key rule is [Authoring templates](../authoring/templates.md).

## If you are an agent

To add a template, write `templates/<name>.llt` in an addon source (`.agents/` in the working directory, `.llmassist/packs/<pack>/`, or `%LOCALAPPDATA%\.llmassist/`). The file must parse as LLT: one or more `@template` blocks, each with a text body and an `@metadata` block whose values are constants. Give a component or slot a unique `guid`, and a skill or sub-agent a unique `strid`; write a `description` for skills and sub-agents as a "when to use" sentence. After writing the file, the change is picked up when your current step ends; if you need it in the same run, call `dass.addon.reload()` once from Lua after the last write. Verify the part in the Prompt library or in the Skills/Sub-Agents list.

The complete LLT syntax, metadata rules, examples and pitfalls are described in [Authoring templates](../authoring/templates.md).

## See also

- [Addons](../addons.md) - what addons are and how to configure them.
- [Addon packs](packs.md) - where template files are found.
- [Skills](skills.md) - skills, including template-based ones.
- [Sub-agents](sub-agents.md) - sub-agents, including template-based ones.
- [Authoring templates](../authoring/templates.md) - how to write an LLT prompt-part file.
