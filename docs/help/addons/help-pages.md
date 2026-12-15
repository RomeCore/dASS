---
order: 110
description: "Help pages are markdown documents in a pack's help/ folder: they appear in the built-in help viewer as a tree of pages and can be read by agents through addon search."
tags: [help page, help pages, help/, documentation, markdown, help viewer, addon]
---
# Help pages

A **help page** is a markdown document placed in the `help/` folder of an addon pack. It appears in the built-in help viewer and is available to agents as a readable document. Help pages are how a pack documents itself for the user and for the assistant at the same time.

The pages in this section are help pages too: they are built into the application from the `docs/help/` folder of the dASS repository. What you read here in the Help tab is exactly what an agent sees when it searches and reads a help page.

## Where help page files live

Help pages live under the `help/` folder of an addon pack, at any depth:

```
my-pack/
  help/
    getting-started.md
    guide/install.md
    guide/install.ru-RU.md
    assets/screenshot.png
```

- Every `.md` file under `help/` is a page. The page path is its location relative to the `help/` folder without the `.md` extension: `help/guide/install.md` is the page `guide/install`.
- The folder tree becomes the tree of the help viewer: folders are categories, pages are leaves.
- Folders named `assets` are skipped when pages are scanned. Images and other files for the pages belong there and are referenced from markdown.

To find out where packs and their `help/` folders are located, see [Addon packs](packs.md). For the complete file format, the locale suffix rules, links and image resolution, see [Authoring help pages](../authoring/help-pages.md).

A minimal help page looks like this:

```markdown
---
order: 10
tags: [install, setup]
---
# Getting started

Install the pack and open **Chat settings → Addons → Packs** to enable it.
```

The frontmatter is optional: a page without it works and is titled by its first `#` heading. The optional `order` field sorts pages among their siblings, `tags` help search and the addon catalogue, and `description` sets the summary shown for the page (without it, the first ordinary text line of the page becomes the summary).

## How help pages are used

### In the help viewer

Open Help from the chat header or from the **Help** tab in the application. The viewer shows a tree of pages on the left and the selected page on the right:

- pages that belong to an addon pack are grouped under the pack's name, so different packs with the same page path do not collide and you can see where a page comes from;
- pages that are not in a pack (the built-in pages and pages from a bare `help/` folder source) are at the top level of the tree;
- a page's title in the tree is its `display-name` if declared, otherwise its first `#` heading, otherwise the last path segment with a capital letter;
- clicking a relative link to another page (for example `[Skills](skills.md)` from a sibling page) opens that page in the viewer; relative links are resolved against the folder of the current page;
- images referenced by a relative path are resolved from the `help/` folder the page came from, so an image at `help/assets/pic.png` is referenced as `../assets/pic.png` from `help/guide/page.md`;
- external links are passed to your browser.

### Language variants

A page can have translations. A translation is a separate file with a locale suffix in its name:

- `install.md` - the neutral version;
- `install.ru-RU.md` - the Russian version;
- `install.de.md` - the German version.

The language suffix pattern is a two-letter language code with an optional region (`ru`, `ru-RU`, `en-US`), written before the `.md` extension. The viewer shows the variant for the current interface language when one exists, otherwise the neutral version (`install.md`), otherwise whatever variant is available. When the interface language changes, the viewer switches the pages to the matching variant without a restart. The same rule chooses the variant an agent reads.

### For agents

Help pages are part of the addon catalogue for the assistant:

- `addon-search` and `addon-list_available` list help pages by **page path** with their description, so the agent can find the page that explains a feature or a file format;
- `addon-info` by page path returns the page's body - the same markdown the viewer shows - along with its tags, source pack and file path;
- the agent sees one entry per page (the variant for the current language), not one per translation.

This makes a pack's help pages a good place to document its own tools, commands, skills and sub-agents: the user reads the page in the viewer, and the agent reads the same page through addon search.

## Configuring help pages

Help pages have no per-agent visibility and no parameters: if the pack is enabled, its help pages are available to the viewer and to agents. To add help pages from an unusual folder, use **Chat settings → Addons → Additional Sources per Type → Help pages** and list the directory or individual `.md` files.

The only switch that hides a pack's pages is the pack itself: turning a pack off in **Chat settings → Addons → Addon Packs** removes its pages from the viewer and from the addon catalogue.

## If a help page does not appear

| Problem | What to check |
|---|---|
| The page is missing from the tree | The file must have the `.md` extension (`.mdx` is not scanned for help pages), must be inside a `help/` folder, and the pack must be enabled. A folder named `assets` is skipped and never becomes pages. |
| The page disappeared after editing frontmatter | The frontmatter YAML must be valid. A broken frontmatter block makes the page fail to parse. |
| A translation is not used | The suffix must match the two-letter language code with an optional region before `.md`: `page.ru-RU.md`. The code must match the current interface language; otherwise the neutral page is shown. |
| A link does not navigate | Relative links are resolved from the folder of the current page and must point to another page path in the same pack (or the same help tree). External links open in the browser. |
| An image is broken | Relative image paths are resolved from the `help/` folder of the page's source. From `help/guide/page.md` an image at `help/assets/pic.png` is `../assets/pic.png`. |
| An agent cannot find the page | Check the page's path and description: the catalogue lists the page path and its description (the frontmatter `description` or the first prose line). Make the opening sentence describe what the page is about. |

## If you are an agent

To add documentation for a pack, write markdown files under `help/` in an addon source (`.agents/` in the working directory, `.llmassist/packs/<pack>/`, or `%LOCALAPPDATA%\.llmassist/`). The folder structure under `help/` becomes the page paths and the viewer tree; use subfolders for categories. Put images under an `assets/` folder and reference them relative to the page. For a translation, create a file with the same page path and a locale suffix such as `.ru-RU.md`.

After writing files, the change is picked up when your current step ends; if you need it in the same run, call `dass.addon.reload()` once from Lua after the last write. Check that the page appears in `addon-search` as a help page and read it with `addon-info` by its page path.

The complete file format, locale suffix rules, title and summary derivation, links and images are described in [Authoring help pages](../authoring/help-pages.md).

## See also

- [Addons](../addons.md) - what addons are and how to configure them.
- [Addon packs](packs.md) - where help page files are found.
- [Authoring help pages](../authoring/help-pages.md) - how to write a help page file.
