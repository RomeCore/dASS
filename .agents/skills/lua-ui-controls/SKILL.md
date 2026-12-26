---
name: lua-ui-controls
description: Author or debug a dASS Lua tool that renders its own Avalonia UI - the AXAML string plus dynamic view model packed by `dass.ui.create_control` and attached with `append_data` (e.g. `dass.tool.current_call():append_data`). Use when a Lua tool needs a custom interface, when it must pause for the user to fill that interface (awaiting a `task.create()` handle), when a control renders nothing or fails to update, when an `ItemsControl` or list stays empty, when its buttons stop working after a chat reload, or when the user asks how Lua-driven UI in dASS is shaped.
---

# Lua UI controls (dASS)

A Lua tool renders its own interface inside the chat by packing an AXAML string plus a view model and appending it to the tool result. Two calls carry the feature:

```lua
local ui = dass.ui.create_control(axaml, vm)   -- pack AXAML + view model into a handle
dass.tool.current_call():append_data(ui)       -- render it under this tool call
```

`create_control` builds no control and validates no markup - it packs a value. The rendering happens later, in the chat, inside a `DynamicAxamlControl`. That delay is both the point and the hazard: nothing raises at the two calls above, so a script whose markup binds the wrong keys - or whose handle was never appended from a running tool - renders an empty box in silence. Every run of this skill ends with four answers on screen: what the AXAML binds, how the script mutates it, how the tool gets the user's answer back, and what survives a reload.

## Steps

### 0. Validate the AXAML

Ensure that your AXAML is valid using `dass.ui.validate_axaml(axaml) -> string or nil` (remember to await, because parsing is called on UI thread):
```lua
local err = await dass.ui.validate_axaml(axaml)
if err then
    print("Validation failure: " .. err)
    return
end
```

### 1. Pack the handle

`dass.ui.create_control(axaml, view_model) -> uicontrol`

- `axaml` - a non-empty string, loaded at runtime, so it uses reflection bindings: `{Binding key}` and `{Binding [key]}`. Keep compiled bindings and `x:DataType` out of the string. The **root element must declare the Avalonia namespace** - `xmlns="https://github.com/avaloniaui"` - or the loader resolves no element types and the control renders as an error box (see *What bites*).
- `view_model` - a Lua table, or `nil`. A table becomes the dynamic view model (step 3); `nil` gives an empty one for purely static markup.

The result is a handle: a plain value, no methods, reusable. The same handle may be appended any number of times, but every append shares one payload: `ui:set_xaml` re-renders all the copies, while removing one host's copy disposes the object the others still show. Keep a handle to one host unless the sharing is exactly what you want.

*Done when:* the call returns a handle and every key the markup binds exists on the table.

### 2. Append it from a tool

`dass.tool.current_call():append_data(handle, [options])`

One handle per call: the second argument is the options table, not another handle. Outside a running tool `dass.tool.current_call()` is `nil`, so `:append_data` fails there; on anything that is not an attachable handle it raises. The append belongs in the tool body - a script that packs a handle and is never run as a tool shows nothing, silently. Every append returns an `additional_data` handle (see `print_namespace_manuals(dass.chat)`).

`options` is the same table on every host that takes one - `tool_call:append_data`, `dass.chat.append_data` and `chat_message:append_data`:

- `visible` (boolean) - hide the payload without detaching it (`false` on a rail item takes it off the strip entirely).
- `temporary` (boolean) - keep it out of the database.
- `surface = "rail"` with `horizontal` (`"left"` / `"right"`) and `vertical` (`"top"` / `"bottom"`) - put the payload on the chat's **input rail** instead of rendering it in place. The rail reads `chat.AdditionalData`, so only `dass.chat.append_data` accepts `surface`; the message and tool-result hosts refuse it. Without `surface` the payload is plain chat additional data.
- `surface = "overlay"` with `title`, `closeable`, `left`, `top`, `width`, `height` - open the payload as a floating window over the chat's messages. `left`/`top`/`width`/`height` are fractions `0..1` of the messages area; without them the window lands in a cascade and is as large as the payload needs. The window is the host's: the user collapses it in place, hides it into the tray or (with `closeable = true`, which destroys the payload - a terminal dies with it) closes it, and that state survives the script's next append under the same `replacement_key`. `visible = false` removes the window entirely, tray row included. Chat only, like the rail.

`dass.chat.remove_data(key)`, `chat_message:remove_data(key)` and `tool_call:remove_data(key)` detach what the key names (a handle, a 1-based index or a `replacement_key` string) and return `false` when there was nothing to detach. `list_data()`, `get_data(key)` and `has_data(key)` are the read side on every host.

*Done when:* the append runs inside the tool body, or the author has named the no-op as the reason nothing renders.

### 3. Drive the view model from Lua

The table **is** the view model. Its shape decides the bindings:

| Lua member | Binding |
|---|---|
| string key → scalar | `{Binding key}` |
| string key → table (dict) | `{Binding key}` (a nested view model) |
| string key → table (array) | `{Binding key}` as `ItemsControl.ItemsSource` (see *Lists and `ItemsControl`*) |
| string key → function | `{Binding key}` as a command |

An `image.*` handle is a value like any other: a member holding one binds to `Image.Source`, and a
table of images binds as an `ItemsControl.ItemsSource` with `{Binding}` inside the item template.
Images are stored with the view model, so a restored widget shows them again.

```xml
<StackPanel xmlns="https://github.com/avaloniaui" Spacing="4">
  <Image Source="{Binding avatar}" Width="64"/>
  <ItemsControl ItemsSource="{Binding gallery}">
    <ItemsControl.ItemTemplate>
      <DataTemplate><Image Source="{Binding}" Width="32"/></DataTemplate>
    </ItemsControl.ItemTemplate>
  </ItemsControl>
</StackPanel>
```

The view model injects two helpers into the table:

- `vm:set(name, value)` - write the member *and* raise the change;
- `vm:notify(name)` - raise the change after writing the table directly.

A table used as an array gets neither: there is nothing to address by name, so replace the whole
member (`vm:set("items", newArray)`) instead.

Two channels carry state, and they are not interchangeable:

- **Commands** - a control invokes Lua. Method semantics: `vm.submit = function(self, param) ... end`, updating through `self:set(...)`.
- **Two-way bindings** - a control writes straight into a member: `{Binding key, Mode=TwoWay}`. `TextBox.Text` and `CheckBox.IsChecked` need no command; read `self.key` inside a later command to pick the value up.

The optional `__changed(self, name, old, new)` fires on **every** view-model write from **either** side - a `vm:set(...)` and a UI write-back both reach it. A member you set from inside it re-enters the handler, so guard that with a flag.

Declare commands with the expression form `vm.submit = function(self) ... end` or the colon form `function vm:submit() ... end`. The dotted statement form `function vm.submit(self) ... end` is a **parser crash** - see *What bites*.

*Done when:* every member the markup binds is written through `set`/`notify`, and every command is declared in a form the parser accepts.

### Lists and `ItemsControl`

A member whose value is a Lua **array** renders as a list:

```xml
<ItemsControl xmlns="https://github.com/avaloniaui" ItemsSource="{Binding items}">
  <ItemsControl.ItemTemplate>
    <DataTemplate>
      <TextBlock Text="{Binding label}"/>
    </DataTemplate>
  </ItemsControl.ItemTemplate>
</ItemsControl>
```

- The nested view model behind an array member **is** a list, so `{Binding items}` is a valid `ItemsSource` as-is.
- `.Items` still resolves and returns the raw array view (the array part as a list object) - use it only when you specifically want that view; both forms are live and binding-equivalent.
- Items are nested view models: inside the `DataTemplate`, bind their members the same way as the top-level table (`{Binding label}`, `{Binding [label]}`, commands).
- The member must actually be an **array**. A dictionary member bound to `ItemsSource` renders an empty list, with no error.
- Refresh by replacing the whole member (`vm:set("items", newArray)`); the control re-points at the new list.

*Done when:* a nested array member is bound as `ItemsSource`, its `DataTemplate` member names match the item keys, and adding an item to the array shows up in the control.

### 4. Await the user

An interactive control does not have to leave the tool running blind: the tool can park until the user acts, then resume with their answer.

```lua
local t = task.create()                                -- completion handle (metatable: set_result / set_error)
local resolved = false
local function resolve(v) if not resolved then resolved = true; t:set_result(v) end end

vm.submit = function(self) resolve({ name = self.name, agree = self.agree }) end
vm.cancel = function(self) resolve(nil) end

dass.tool.current_call():append_data(dass.ui.create_control(xaml, vm))
time.set_timeout(600000, function() resolve(nil) end)  -- safety net: the tool can never hang forever

local result = await t                                 -- suspends the script; the UI stays live and clickable
if result then ... use result ... end
```

The control renders and stays interactive **while the script is parked on `await`** (verified: a live `set_interval` ticker and a button click both fired mid-await). The command resolves the handle from its closure. No command is needed for *input* - a TwoWay field is already in `vm` by the time `submit` runs.

*Done when:* the tool resumes exactly once - on the user's action or the safety timeout - and the resumed branch reports what it got.

### 5. Expect the reload

The tool call persists the UI: the AXAML string and a BSON **snapshot** of the view model travel with it, and on reload the view model is rebuilt from that snapshot. Functions are part of the snapshot: each one is stored as bytecode and revived on load, so command-bound buttons keep working. Consequences:

- **The code survives, the upvalues do not.** Scalars, containers and `function(self, ...)` commands come back; a captured `local` comes back as nil, so a command that closed over it fails at the click (logged, not rendered). Write commands against `self` and keep their state in the table - `self` is the only state a revived function still has. `__changed` follows the same rule; a value that is not Lua code (an API callback, a userdata) never survives and comes back missing.
- **Only top-level members are snapshotted.** Nested mutation reaches the snapshot at the next top-level write.
- **Re-arm only if you relied on a closure.** Re-running the same `lua-execute` re-injects fresh functions and re-binds captured state under the persisted layout.
- **Bytecode is versioned.** A function whose bytecode the running build cannot read stays a marker string and renders as a disabled command - never erased.

*Done when:* every command on the control is written as `function(self, ...)` with its state in the table, so a reload leaves the buttons working.

### 6. Verify in a real tool call

`lua-execute` is itself a tool, so both APIs work inside it and the control renders under that call. Paste the markup and the view model, append the handle, watch the rendered result, change a member with `set` and confirm the UI follows; if the control awaits, click through it and confirm the script resumed.

*Done when:* the control rendered in a real tool call, a scripted `set` changed what the markup shows, and any `await` was resumed by a real click.

## Reference

### The dynamic view model, precisely

- Backed by the Lua table itself (`LuaValueDynamicViewModel`).
- Members project live: scalars as raw values, nested tables as cached child view models, functions as asynchronous commands.
- Service keys `set`, `notify`, `__changed` are hidden from bindings, so they cannot collide with data members.
- Both `{Binding key}` and `{Binding [key]}` resolve, and both refresh on `set`/`notify`.
- `__changed` is not Lua-only: a UI write-back into a member fires it too (verified - a `TextBox` edit produced the exact character count Lua reported back).
- `nil` view model → an empty `DictionaryDynamicViewModel`: it renders, with no Lua-side members.

### Arrays, lists and items, precisely

- `Items` on a structured view model is a `DynamicArrayView`: a read-only `IReadOnlyList<object?>` over the array part, with items materialized on demand and cached per index.
- The structured view model **is itself the list** over its array part, so a container member can be bound as `ItemsSource` directly; `.Items` returns that same array part as an explicit view object.
- Array length comes from the source: the Lua `#` (array part) for `LuaValueDynamicViewModel`, `INodeArrayValue.Items.Count` for `NodeValueDynamicViewModel`. Only the contiguous `1..n` array part counts.
- Writing or notifying a member of the owning view model raises a collection reset, so a bound list refreshes from the live data.
- A view model whose root is an array binds as the list itself (`ItemsSource="{Binding}"`).
- `Count` is dual-purpose on a structured view model: the public `Count` is the number of dictionary entries, while the list length is the array part's length.

### When a list renders empty

Rendering errors are silent, so walk the list from the outside in:

- The bound member is actually an **array** (elements under `#`), not a dictionary.
- The `ItemsControl.ItemTemplate` member names match the item keys exactly (same case).
- The append ran inside a running tool (`dass.tool.current_call()` is not `nil`).
- The script did not error before the append - on error `print` is dropped, so write a marker to a file with `fs.write` and read it back.
- A scripted change did not appear: it went through `set`/`notify` (a plain `vm.key = ...` stays frozen).

### Awaiting input, precisely

- `task.create()` returns a handle whose metatable exposes `set_result(value)` and `set_error(err)`. There is **no manual entry** - reach it by introspection (`getmetatable(t)`).
- `await t` suspends the script until the handle resolves and yields the value (verified).
- The suspension parks the script, **not the UI thread**: the control keeps rendering and responding while the tool awaits.
- Resolution is first-wins: a second `set_result` on the same handle raises.
- **No safety net means no bound** - with nothing resolving the handle the tool waits on the user (or the execution cancel). A `time.set_timeout` that resolves it is the backstop.

### What the markup may contain

Any Avalonia markup, with any root `Control` (not only panels). The root element **must** carry the Avalonia namespace (`xmlns="https://github.com/avaloniaui"`); without it the loader resolves no element types at all and the control renders as an error box. Further namespaces are declared per prefix as usual (`xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"`, `xmlns:loc="using:..."`). Binding is reflection-based and flows both ways - a `TwoWay` binding writes back through the same view model. The fragment has no code-behind and no event handlers; a control either binds a member or invokes a command. It runs with full trust and may reference any type the loader resolves.

### What persists, and how

The additional data stores its AXAML string plus a `BsonValue` snapshot of the view model, built from the Lua table through `LuaStructuredConverter` → `BsonStructuredConverter` in tolerant mode. A Lua function is written as a marker string carrying its bytecode (`"\u0000dass:lua-fn:v1:" + base64`); everything that is not Lua code - a C# callback, a userdata, a task - is dropped, while containers keep the entries that convert. On load the markers are revived and the table is wrapped in `LuaValueDynamicViewModel`: that, not the flag, is what turns a member back into a command, since `NodeValueDynamicViewModel` never creates one.

The same marker is what `store.chat` and `store.file` keep, so a function parked in a store outlives a reload the same way - the one difference is that `store.import` reads somebody else's file and does not revive.

### Where the code lives

| Concern | File |
|---|---|
| `dass.ui.create_control` | `Scripting/Lua/API/LuaApiUi.cs` |
| The `uicontrol` handle | `Scripting/Lua/LuaUiControl.cs` |
| `append_data` | `Scripting/Lua/API/LuaApiToolResult.cs`, `LuaApiChat.cs`, `LuaChatMessage.cs` |
| `remove_data`, the handle → payload table | `Scripting/Lua/LuaDataAttachmentDispatcher.cs` |
| The `[options]` table (`visible`, `temporary`, `surface`) | `Scripting/Lua/LuaAttachmentOptions.cs` |
| The rail item and the input rail itself | `LLM/MVVM/Additional/Chat/AdditionalChatDataInputRailItem.cs`, `LLM/MVVM/ChatInputRailViewModel.cs` |
| The renderer | `Controls/DynamicAxamlControl.cs` |
| The additional data + view | `LLM/MVVM/Additional/DynamicAxamlControlAdditionalData.cs` (+ `.axaml`) |
| Tolerant Lua → structured conversion | `StructuredValues/Converters/LuaStructuredConverter.cs` |
| The same marker for `store.*` | `Scripting/Lua/Store/LuaStoreValueConverter.cs` |
| The array/list surface (a container member as `ItemsSource`) | `MVVM/Dynamic/StructuredDynamicViewModel.cs` (`Items`, list projection) |
| The read-only array view | `MVVM/Dynamic/DynamicArrayView.cs` |
| Dynamic member reflection (how `{Binding key}` resolves) | `MVVM/Dynamic/DynamicViewModelTypeInfo.cs` |
| `task.create()` (the await handle) | `AsyncLua` repo → `src/AsyncLua/Libraries/TaskLibrary.cs` (not in dASS) |

### What bites

- **A markup fragment with no Avalonia namespace** renders an error box reading `Failed to render dynamic UI: Unable to resolve type <X> from namespace ` - note the **empty** namespace: the root element resolved no types. Put `xmlns="https://github.com/avaloniaui"` on the root element. This is the most common reason a control that "should" render fails.
- **A bind that misses the table** renders empty - nothing validates the string, so nothing warns.
-- **Control creation fails at render time, not the call time** - use `async dass.ui.validate_axaml(axaml)` for validation or see logs via `dass.log.query{ text = "AXAML" }` (see `dass.log` API manuals for more details)
- **Markup written for compiled bindings** (`x:DataType`, `{CompiledBinding}`) fails at render time, not at `create_control` time.
- **`append_data` from a script that is not a running tool** is a silent no-op.
- **A member written with plain `vm.key = ...`** stays frozen until `vm:notify(key)` runs.
- **`set` / `notify` on an array table** - no helpers were injected into it; notify the member that
  holds the list.
- **`set_result` called twice** raises - resolve the handle behind an idempotent guard.
- **A member set from inside `__changed`** re-enters the handler - guard it with a flag.
- **`await` with no safety timeout** waits forever if the user never acts.
- **`print` output is discarded when the script errors**, so a failing UI script cannot be traced with `print` - write the trace to a file with `fs.write` and read it back.
- **A plain `[[ ... ]]` cannot hold `]]`** - it ends the string there and the rest fails to parse. Add a level instead of concatenating pieces: `[==[ ... ]==]` parses and runs, levels included.
- **A list member that is actually a dictionary** renders an empty `ItemsControl` with no error - confirm the member is an array (use `table.is_array(t) -> boolean`).
