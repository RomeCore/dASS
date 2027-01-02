---
order: 200
description: "Authoring help pages: help/ folder layout, page paths, locale suffixes, optional frontmatter, title and summary derivation, markdown links and images, pack grouping and agent visibility."
tags: [authoring help page, help page file, help/, page path, locale suffix, description, markdown, links, images, documentation]
---
# Authoring help pages

This page is the complete contract for a help page file. For what a help page is and how it is used in the viewer and by agents, see [Help pages](../addons/help-pages.md).

A help page is a plain markdown document placed under the `help/` folder of an addon source. Its location under `help/` is its identity and its place in the viewer tree.

## File, page path and locale

Help pages are discovered from every `.md` file under a `help/` folder, at any depth:

```
my-pack/
  help/
    overview.md              -> page "overview"
    guide/install.md         -> page "guide/install"
    guide/install.ru-RU.md   -> page "guide/install", locale ru-RU
    assets/screenshot.png    -> skipped as a page, usable as an image
```

- **Page path** - the file's location relative to the `help/` folder, with forward slashes, without the `.md` extension and without the locale suffix. `help/guide/install.md` is the page `guide/install`.
- **Locale suffix** - an optional `.<locale>` right before `.md`, where the locale matches `^[a-z]{2}(?:-[A-Z]{2})?$`: `install.ru.md` (Russian), `install.en-US.md` (US English). A file without a valid locale suffix is the neutral version of its page.
- **`assets` folders are skipped** when pages are scanned, at any depth. Put images in an `assets/` folder so they are not mistaken for pages. The extension `.md` is the only page extension scanned; `.mdx` is not picked up.
- **One page per path and locale.** Pages with the same path in different packs are different pages: they are scoped by the pack and appear under the pack's name in the tree. Pages from a bare `help/` folder source and the built-in pages share the top-level scope.
- The frontmatter is **optional**. A page without it works; its title comes from its first heading and its summary from its opening prose line.

## Frontmatter

The frontmatter, when present, is a YAML block between two lines of `---` at the top of the file. It uses the common addon frontmatter fields; the useful ones for help pages are:

| Field | What it means |
|---|---|
| `description` | The one-line summary shown for the page in the addon catalogue and in `addon-search` / `addon-info`. If omitted, the summary is derived from the page's opening prose line (see below). |
| `order` | A number that sorts the page among its siblings in the tree. Smaller values go first; pages with equal `order` are sorted by path. |
| `tags` | Search and filter words for the addon catalogue. |
| `display-name`, `title` | The title shown in the tree. If omitted, the first `#` heading of the page is used; if there is no heading either, the last path segment is capitalized. |
| `icon` | The icon shown next to the page in the tree. The value is the same icon reference every other place uses - a Material Icons name such as `BookOpenPageVariant`, or `path:<svg path data>`; see [Icons](../developers/icons.md). An unknown name shows the fallback glyph, not a diagnostic. |
| `locale` | Overrides the locale derived from the file name suffix. Usually not needed - use the file name suffix. |

The page's **name is not taken from the document**: it is always the page path from the file location. A `name` field in frontmatter is ignored for the page path and does not rename the page. The tree layout and the page identity stay in sync because both come from the folder tree.

Example:

```markdown
---
order: 10
tags: [install, setup]
description: Install the pack and enable it in the Addons settings.
icon: BookOpenPageVariant
---
# Getting started

Install the pack and open **Chat settings → Addons → Addon Packs** to enable it.
```

A broken YAML block (invalid syntax) makes the page fail to parse and it does not appear in the tree or in addon search.

## Title and summary derivation

**Title** (shown in the tree):

1. `display-name` / `title` from frontmatter, when present;
2. otherwise the first markdown heading of the page (`# Heading` - a level-1 heading; the match is on the first line starting with `# `);
3. otherwise the last segment of the page path, capitalized (`guide/install` without a heading becomes `Install`).

**Summary** (the description used by the addon catalogue and addon search):

1. `description` from frontmatter, when present and non-empty;
2. otherwise the first **prose line** of the document: lines inside fenced code blocks, headings, block quotes, tables, list items (including ordered list items) and lines starting with `-`, `*`, `+`, `=` are skipped; the first ordinary line is flattened (links become their text, emphasis markers are removed, whitespace is collapsed) and truncated to 200 characters at a word boundary.

This is why the opening sentence should say what the page is about: a reader sees it as the page summary in addon search, and an agent picks a page based on the page path and that summary. A page with only headings, tables and lists has no derived summary unless it declares `description`.

## Links and images

### Page links

Relative markdown links navigate within the viewer:

```markdown
See [Addon packs](packs.md) for where packs live.
See [Skills](skills.md).
```

- The link target is resolved relative to the folder of the current page (the page's category path): from `addons/skills.md`, `packs.md` resolves to `addons/packs`; `../addons.md` resolves to `addons` (parent segments are collapsed).
- A trailing `.md` is optional: the viewer strips it before lookup. A `#fragment` at the end is stripped from the lookup path; the viewer navigates to the page (it does not scroll to an anchor).
- The resolved path is looked up **in the same help tree scope** as the current page - the same pack for a pack page, the top-level scope for a built-in or bare-`help/` page. A relative link cannot cross from a pack's help tree to a built-in page; use an absolute URL or write the information in the same tree if a link must be clickable.
- When the target page has translations, the viewer shows the variant for the current language.
- Links with a scheme (for example `https://...`) are passed to the shell and open in the browser.

### Images

```markdown
![The addons page](../assets/addons.png)
```

- Relative image paths are resolved against the current page's folder and then against the root `help/` folder of the page's source, exactly like page links. From `help/guide/install.md`, an image at `help/assets/pic.png` is `../assets/pic.png`.
- Recognized image extensions: `.png`, `.jpg`, `.jpeg`, `.gif`, `.svg`, `.webp`. Image links with a scheme (for example `https://...`) are left untouched.
- Images remain files in the source pack or in the built-in help assets; they are not inlined into the markdown.

## Pack grouping and language selection

- Pages from a pack (a source with a pack identity) form a **scope** shown in the tree as a root node named after the pack; the pack's page paths are the children of that node. This keeps pages of different packs with the same path apart and tells the user which pack a page came from.
- Built-in pages and pages from a plain `help/` folder source share the top-level scope and are not wrapped in a pack node.
- For each page path, the **viewer** picks the variant matching the current interface language, then the neutral variant (no suffix), then any available variant. Changing the interface language switches the pages live.
- **Agents** see one entry per page path (not one per translation), chosen by the same preference: the current application language, then neutral, then any. `addon-search` lists the page path and summary; `addon-info` by page path returns the full markdown body, so an agent reads the same document the user sees.

## Design rules for pages

- **Keep the page path meaningful**: it is the page's identity, its title fallback and its search key. `addons/skills` is found by "skills" much better than `notes/1`.
- **Write the opening line as a summary** even if `description` is declared - the first prose line is what a reader sees first.
- **Use folders for categories**; the folder tree is the viewer tree. Order pages with `order` when they should read in a specific sequence.
- **Write the translation as a file with the same path and a locale suffix**, not as a section inside the neutral page.
- **One page, one topic**: an agent looks up a page by its path and reads the whole body; long mixed pages waste its context.
- **Relative links and images stay in the `help/` tree**; use them for local navigation, absolute URLs for the web.

## Checking and common mistakes

After editing the file, save it. The change is picked up without a restart (or at the end of the assistant's current step if the assistant wrote it; `dass.addon.reload()` picks it up immediately inside the same run). Open Help and check that the page appears under the expected tree node, with the expected title, and that links navigate and images render. For an agent view, check that `addon-search` finds the page by its path/summary and that `addon-info` returns the body and reports diagnostics: it says explicitly when the page is absent from the addon set (a disabled pack or a file outside the scanned folders), when it has a fatal diagnostic, and when it is disabled for the agent - and it shows the addon's diagnostics, fatal or not.

Common mistakes:

- **The page does not appear.** Wrong extension (not `.md`), not inside a `help/` folder, inside an `assets/` folder, or broken YAML frontmatter.
- **The page title is wrong.** `display-name`/`title` in frontmatter wins; otherwise the first `# ` heading; otherwise the capitalized last path segment. A second-level heading does not count as the title.
- **The summary is empty in addon search.** The page has no `description` and no ordinary prose line (only headings, tables, lists or code blocks).
- **Two pages collide.** Same page path and same locale in the same scope (same pack or same top-level source). Give one of them a different path or pack.
- **A translation is ignored.** The suffix must match `^[a-z]{2}(?:-[A-Z]{2})?$` before `.md` (for example `.ru-RU.md`), and must match the language being displayed.
- **A link does nothing.** The target is outside the same help tree scope, the path does not resolve from the current page's folder, or the target page path does not exist. Anchors are stripped and do not scroll.
- **An image is broken.** The path is resolved from the page's folder into the `help/` root; an extension outside the supported list is left unrewritten; a path with a scheme is not rewritten.
- **A page's `name:` in frontmatter has no effect.** The page path always comes from the file location; do not rely on a `name` field.

## See also

- [Help pages](../addons/help-pages.md) - what help pages are and how to read them in the viewer and with agents.
- [Addon packs](../addons/packs.md) - where `help/` folders are found.
- [Authoring addons](../authoring.md) - where addon files go and how to check them.
- [Common frontmatter fields](frontmatter.md) - the shared metadata fields.
