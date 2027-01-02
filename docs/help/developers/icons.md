---
order: 10
description: "The icon reference: the pack:data form an icon value has, the Material and SVG path packs, every place that accepts an icon, what happens when a name is wrong and how to find a name that exists."
tags: [icon, icons, icon pack, material icons, material, svg path, path pack, icon syntax, visual icon, fallback glyph]
---
# Icons

An icon in dASS is a small text value with two parts: an **icon pack** and the **data** that pack understands. The canonical form is `<pack>:<data>`. A value without a colon is the shorthand for the Material pack, so `Cards` and `material:Cards` are the same icon.

The value is written into addon files, `pack.json`, help pages and Lua calls; the interface turns it into a monochrome glyph painted with the colour of its surroundings.

## The icon value

| Form | Example | What it means |
|---|---|---|
| `Name` | `Cards` | A Material Design icon by name. Same as `material:Cards`. |
| `material:Name` | `material:FolderCog` | A Material Design icon with the pack written out. |
| `path:<svg path data>` | `path:M12 2 L2 22 H22 Z` | One SVG path, drawn as a custom glyph. |

- **Material names** are the PascalCase names of the Material Design Icons set (over 13 000 of them), for example `Cards`, `Wrench`, `FolderCog`, `ScriptTextOutline`. The lookup is case-insensitive. Some glyphs have several names (an alias and its canonical name are the same glyph); `icon.get` returns the canonical one.
- **`path:`** takes path data only - the `M m Z z L l H h V v C c S s Q q T t A a` commands and numbers. An `<svg>` wrapper, `fill-rule`, `style` or several separate `<path>` elements are not parsed: the value is the content of one `d` attribute.
- **The glyph has no colour of its own.** It is painted with the foreground colour of the place it is shown in, so an icon follows the theme and the state of its control.
- **Sizing.** A Material glyph lives in its 24x24 grid; a `path:` glyph has no such grid, so it is scaled to its own bounds and fills the box it is given.
- **No value means no icon.** An empty value draws nothing and is not an error.

## Where an icon is accepted

| Place | Field | What it shows |
|---|---|---|
| Addon frontmatter | `icon` | The glyph on the addon card. See [Common frontmatter fields](../authoring/frontmatter.md). |
| Addon frontmatter | `category-icon` | The category the addon belongs to: its group card and the category chip. When the addons of one category declare different icons, the one declared by the most of them is shown. |
| `pack.json` | `icon` | The pack in the pack list and on the pack group card. See [Addon packs](../addons/packs.md). |
| Help page frontmatter | `icon` | The glyph next to the page in the help tree. See [Authoring help pages](../authoring/help-pages.md). |
| Lua tool call | `call.status_icon` | The live status icon of the running tool call. |
| Lua message part | `icon` | The part of a `dass.chat.append_part` call and the `part` field of a `json-output` answer. See [Authoring slash commands](../authoring/commands.md). |
| Lua dynamic UI | `icon` | The `icon` option of a `dass.chat.append_data` surface. |

## When the name is wrong

Nothing fails. A wrong icon does not make a file invalid and does not produce a diagnostic, because the value is parsed by its shape only: anything with a colon is a pack plus data, anything without one is a Material name.

The renderer draws the **fallback glyph** - an alert circle - in red, and shows a tooltip that says which part is wrong:

| Tooltip | Cause |
|---|---|
| `Unknown icon pack in "foo:Bar".` | The part before the colon is not a pack dASS knows. |
| `Invalid icon data in "material:Nope".` | The pack exists, but the data is not a name or a path it knows. |

Because a wrong name looks like a red alert circle rather than a message on the card, check the icon after you write it.

## Finding a name that exists

- Take the Material name from the Material Design Icons set: it is the PascalCase name of the glyph (`FolderCog`, not `folder-cog` or `folder cog`).
- From Lua, check the name before writing it: `icon.exists("Cards")` answers whether the name exists, `icon.get("Cards")` returns a table with the canonical `name` and the numeric `kind`, `icon.list("folder")` lists every name containing the substring, and `icon.random()` returns a random one. The `icon` namespace has its own manual; read it with `addon-info` (the Lua API `icon`).

## Common mistakes

- **Wrong name shape.** `folder-cog`, `folder_cog` and `folder cog` are not Material names; `FolderCog` is.
- **A second path or a wrapper.** `path:` accepts path data, not an `<svg>` element and not two separate paths.
- **Reading the tooltip as a diagnostic.** The error exists only in the rendered glyph; the addon card stays clean, and the addon itself keeps working.
- **Expecting the glyph to bring its own colour.** The icon is tinted by its host; the colour is set by the place that shows it, not by the value.

## If you are an agent

Verify an icon name before you write it into a file: call `icon.exists("<name>")` or `icon.get("<name>")` from Lua, or pick the name from `icon.list("<part of the word>")`. Do not trust a value you made up: a wrong name does not fail any check, it only renders the red fallback glyph, so the mistake survives until somebody looks at the screen.

When you write a `path:` icon, pass the content of a single SVG path: no quotes, no `<svg>` wrapper, no attributes.

For the rest of the Lua API manuals, use `addon-info` by the API name.

## See also

- [For developers](../developers.md) - the rest of the developer manuals.
- [Common frontmatter fields](../authoring/frontmatter.md) - the `icon` field of an addon file.
- [Addon packs](../addons/packs.md) - the `icon` field of `pack.json`.
- [Authoring help pages](../authoring/help-pages.md) - the `icon` field of a help page.
