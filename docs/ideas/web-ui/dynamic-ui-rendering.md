# Render and drive dynamic widget UI in the WebUI

Status: ready-for-agent
Type: task
Blocked by:

## Requested

- The desktop dynamic XAML UI and the way the Lua API applies it (`dass.ui.create_control` plus
  `dass.tool.result.append_data`, the renderer behind them, and the path the widget takes to the message) are the
  starting point.
- The WebUI cannot render Avalonia markup, so a way to present dynamic widget UI in a browser is required.
- Preferred shape: an author-supplied pair of presentations — XAML and HTML, each one optional — where the HTML half
  is filled with data by a template layer (Handlebars-like, or a small markup language of its own): lists, text and
  other structures.
- The pair is expected to be cheap for the authors, because the addons that ship this UI are usually written by
  agents.
- Where an addon ships no HTML half, an agent converts the XAML at runtime, with a cache.
- Two-way bindings — buttons, fields, checkboxes — are named as the open problem.
- The presentation of a widget is stated as a fidelity ladder: a native component when the widget has one, otherwise an
  HTML presentation, otherwise server-side pixel rendering with input redirected back to the widget.
- The HTML half is proposed as a markup language of its own instead of a general template engine: conditionals and
  iteration only, bindings resolved by the markup itself, and every other part of the document handed to the renderer
  as raw text so scripts, styles and ordinary tags reach the browser unchanged.
- The HTML half is expected to re-render fully whenever the view model changes.
- Control-set symmetry between the two front ends is not required; the asymmetry is expected to be handled by the
  presentation rather than removed.
- The ladder is accepted as expensive and slow to build; its complexity is not a reason to reject it.

## Proposed design

The pair is accepted as the authoring model. Corrections and additions:

| Rung | Selected by | What renders |
|---|---|---|
| Compiled component | Widget kind | A real component, with the framework's events and accessibility |
| Instance template | The widget's HTML half | The compiled template tree |
| Generic view | Nothing above matched | The data tree, readable and partly actionable |
| Pixels | XAML only | Server-rendered frames, input forwarded back |

- **The ladder is keyed by widget kind, not only by data type.** Every dynamic widget shares one additional-data
  type, so a native component cannot be selected by type alone; a declared kind is what the registry resolves, and
  the remaining rungs are selected by what the widget actually ships. A pack that ships only scripts cannot register
  a component, so that rung mostly serves built-in widgets.
- **The axis is `data + actions + N presentations`, not `XAML ↔ HTML`.** A widget persists its markup (`Axaml`) and
  its view model (`Data`, a BSON snapshot). A Lua function now travels in that snapshot too: it is stored as a marker
  string carrying the dumped bytecode (`LuaStructuredConverter.FunctionMarker`) and revived for the desktop after a
  reload. The persisted data is therefore still the exact payload a template engine wants - but `Data` is no longer
  scalar-and-container-only, so the web side has to read a marker string as "an action exists, it is not renderable
  here" rather than as member data (see *Unavailable actions* below).
- **The WebUI is not a separate data path and needs no RPC layer.** The web host is Blazor Server started from a
  chat-scoped service that lifts the chat's own service instances into the ASP.NET host as singletons, and the chat
  page injects the same `Chat` object. Components run in-process with the Lua interpreter and with the live view
  models on the tool calls, so a click arriving over the circuit can reach the live widget directly.
- **The floor is deterministic: a generic view built from the data tree** — members as label/value rows, containers
  nested, arrays as lists, commands as disabled buttons, dictionary-versus-array distinguished. Third-party addon
  packs discovered from other runtimes' home folders will never ship an HTML half. A compiled component outranks the
  template, the LLM conversion is sugar, and the generic view is the floor that never depends on a model call.
- **The template compiles to a render tree, not to a document string.** Updates are the component renderer's diff, so
  element identity, focus and caret survive without a patch channel of our own. The caret and write/echo risk belongs
  to string re-rendering, which is not the mechanism; a full re-render of a small widget is the normal update, and a
  template that is expensive to evaluate is a template to simplify.
- **Two-way binding is one funnel.** A single chat-scoped interaction service walks the path (nested members and
  array elements included), writes the member and forces a top-level notification, so the desktop view refreshes and
  the snapshot is persisted. Values are coerced by the existing member's type.
- **One marker contract of four attributes:** `data-dass-bind` (reflects a member, and writes it when placed on a
  field), `data-dass-on` (commit on `change` by default, `input` opt-in), `data-dass-action`, `data-dass-payload`.
  Array paths are 0-based, matching the dynamic view model's indexer.
- **Buttons dispatch by member name into the existing asynchronous command surface.** The Lua idiom reads `self`, so a
  payload is optional, and the two-way problem reduces to getting the field values into the view model before the
  click.
- **Unavailable actions need no special machinery:** a member is an action only when it is a live command. On the
  desktop that is a revived function; on the web it is a recognised marker string, and any other member is data, so
  a conditional on the same distinction disables the action. A marker the running build cannot revive stays a string
  and renders as a disabled action, never as data to interpolate.
- **The desktop keeps its direct command binding.** The desktop user is the application owner and the shared
  null-command rule already yields parity on the disabled state; routing desktop clicks through the interaction
  service would add a second dispatch path for no behavioural gain. Revisit if the desktop ever needs an
  authorization or policy hook on widget actions.
- **Binding markers are compile-time syntax, not runtime markers.** The four attribute names stay, but the walk turns
  them into real elements with the framework's event callbacks, so nothing scans the DOM, no JavaScript delegates
  clicks and no patch channel exists. The contract survives; the runtime scan does not.
- **No HTML parser is written.** A directive pre-pass rewrites conditionals and iteration into custom elements, which
  leaves the document parseable by the HTML parser the project already depends on; the walk then emits directives as
  control flow, binding elements as real elements, and untouched subtrees verbatim.
- **A raw run stops at the first node whose subtree carries a directive or a binding.** Everything else stays
  byte-identical to the source, which is what keeps styles, scripts, comments and hand-written formatting intact.
- **The template language is five constructs:** conditional, alternative branch, iteration, interpolated expression,
  raw output. Output is escaped by default; style and script contents are never interpolated, so
  a stray `@` in CSS needs no escaping. Bindings are attributes, so they never overlap with directives.
- **Expressions are evaluated against the Lua-backed view model**, with compiled expressions cached per source string;
  a path-only evaluator is the fallback if per-render evaluation cost shows up.
- **Raw markup content is inserted as HTML:** styles apply, script elements do not execute. Script support means a
  post-render helper and an explicit trust decision, not a side effect of passing markup through.
- **The web side consumes the live additional-data instances.** The chat host and the circuit share the process and the
  service instances, so an action is a member lookup on the live command surface.
- **The web side must not rebuild the data from the persisted snapshot or re-attach chat services from the circuit
  scope.** A snapshot rebuild yields a view model without live commands, and a circuit-scoped attach re-points shared
  state away from the desktop.
- **Actions and expression evaluation run through the chat's UI dispatcher.** The interpreter is single-threaded and
  collection notifications are raised on the UI thread; a circuit thread reaching the view model directly violates
  both.
- **Images need no endpoint for widget-sized content:** an image is already persisted as a format-plus-base64 marker,
  so it projects into a data URI without decoding. A size threshold hands large images to a chat-scoped resource
  request instead.
- **Array members carry no helper members**, so a template iterates them read-only or replaces the whole member.
- **Every widget records the rung that rendered it.** Without that marker the ladder becomes unexplained behaviour for
  both the addon author and whoever diagnoses the WebUI.
- **One action dispatcher serves all rungs**, so a template button, a generic-view button and a pixel-surface input
  cannot diverge.
- **The pixel rung is a separate headless render process**, one frame channel and one input channel per widget, with
  hard limits on rate, size and lifetime. The same process produces widget thumbnails and reference screenshots for
  tests, so its cost is amortised rather than paid for one fallback.
- **Template compilation mirrors XAML compilation:** compile once to a cached tree keyed by source and revision, offer
  a validation call to authors, and allow runtime replacement of the template.
- **The converter is fed the view model's schema**, not the markup alone: member names with their kinds (scalar,
  container, array, command). Its output is validated against that schema, cached by markup hash plus schema hash plus
  prompt version, falls back to the generic view, and stays off the render path.
- **Security is part of the work, not a follow-up:** rendered HTML is sanitised (script-ish tags, `on*` attributes,
  `javascript:` URLs, raw interpolation), markers never come from interpolated data, and every write and action is
  scoped to the calling chat.

## Prerequisite

The WebUI currently renders no additional data at all — not the widget, not attachment chips, not token costs. The
per-type web view routing (the web analogue of the desktop's view-model to view mapping) has to exist before any of
the above has somewhere to render, and the generic view has to exist before the template and the pixel rung have a
fallback to fall back to.

## Not in scope

- Translating XAML into HTML mechanically, including a control-by-control converter. Arbitrary Avalonia markup has
  no faithful HTML-side representation; the agent-assisted conversion is a convenience over the generic view, never a
  parity guarantee.
- A general-purpose template language or an HTML tokenizer. The directive pre-pass over the existing parser covers the
  stated syntax; anything larger is a different project.
- Running Avalonia client-side through WebAssembly. It answers a different question (a client runtime, not a
  server-rendered page) and duplicates the front end.
- Rendering widgets through the desktop document HTML renderer. It is document-oriented and has no interactive form
  elements.
- A neutral widget vocabulary compiled to both front ends; only worth it if the web becomes a first-class front end.
- Per-user widget state: several web clients on one chat share one view model, last write wins.

## Comments
