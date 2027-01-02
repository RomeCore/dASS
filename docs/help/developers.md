---
order: 200
description: "Manuals for developers: the icon reference for addons, scripts and help pages, and the section where the AsyncLua and LLT manuals live as they are written."
tags: [developers, developer reference, manual, manuals, icon, icons, material icons, svg path, asynclua, llt]
---
# For developers

This section holds the reference manuals for the formats that addons, scripts and help pages share. The [Addons](addons.md) section explains what each kind of addon is and how to configure it; the [Authoring addons](authoring.md) section is the contract for one addon file. This section is one level lower: it documents the shared formats that an addon file or a script refers to instead of repeating them on every page.

## Manuals

| Manual | What it covers |
|---|---|
| [Icons](developers/icons.md) | The icon reference every addon uses: the `icon` frontmatter field, `pack.json`, help pages, tool and message part icons and Lua status icons. What the value looks like, which icon packs exist, what happens when the name is wrong and how to find a name that exists. |

More manuals are planned for this section:

- **AsyncLua** - the Lua engine of the application, an extended Lua with `async`/`await` support. It is what runs scriptable tools, commands, prompt contexts, hooks and Lua scripts.
- **LLT** - the template language of templates and prompt parts.

Until those manuals are written, their contracts live on the pages of the kinds that use them: [Lua scripts](addons/lua-scripts.md), [Authoring Lua scripts](authoring/lua-scripts.md), [Templates](addons/templates.md) and [Authoring templates](authoring/templates.md).

## If you are an agent

Read the manual here before you invent a value for a shared format. An icon name you make up does not fail the file: the icon silently renders as a fallback glyph, so a wrong name is easy to ship unnoticed. The [Icons](developers/icons.md) page tells how to check a name with the `icon` API before you write it into a file, and which places accept an icon at all.

When you write documentation for an addon pack, the icon manual belongs in the pack's own `help/` tree only if the pack has its own icon rules; otherwise link the reader to this shared page instead of repeating the reference.

## See also

- [Icons](developers/icons.md) - the icon reference.
- [Addons](addons.md) - what addons are and how they are configured.
- [Authoring addons](authoring.md) - how to write an addon file.
