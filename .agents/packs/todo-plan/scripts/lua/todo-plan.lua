--[[
name: todo-plan
title: Todo & Plan Mode helpers
description: Shared state, the todo list store and the UI controls for the todo list and plan mode.
namespace: todoplan
dependencies:
  - dass
  - dass-chat
  - dass-ui
  - dass-locale
  - store
  - string
  - table
manuals: |
  --- todoplan - todo list and plan mode state

  FUNCTIONS:

  --- todoplan.is_plan_mode() -> boolean
    Whether plan mode is on in this chat.

  --- todoplan.set_plan_mode(on) / todoplan.toggle_plan_mode() -> boolean
    Turns plan mode on or off and refreshes the toggle on the input rail.

  --- todoplan.items() -> table
    A copy of the todo items: { id, text, status } with status pending, in_progress or completed.

  --- todoplan.add_item(text) -> item or nil
    Appends a pending item with a fresh id and returns it.

  --- todoplan.update_item(id, text, status) -> boolean
    Changes the text and/or the status of one item.

  --- todoplan.set_item_text(id, text) -> boolean
  --- todoplan.set_item_status(id, status) -> boolean
  --- todoplan.toggle_done(id) -> boolean
  --- todoplan.remove_item(id) -> boolean
  --- todoplan.clear_items()
  --- todoplan.replace_with_steps(steps) -> number
    Replaces the list with new pending items, one per non-empty step.

  --- todoplan.list_text() -> string
    The list as the model reads it; empty when there are no items.

  --- todoplan.plan_mode_context(previous) -> string or nil
    The supersede text for the plan-mode prompt context; nil means no stamp.

  --- todoplan.todo_context(previous) -> string or nil
    The supersede text for the todo-list prompt context; nil means no stamp.

  --- todoplan.plan_call_denial(tool, behaviours, allow_text, block_text, reason_text) -> string or nil
    The reason a tool call is blocked while plan mode is on, or nil when the call is allowed.
    The addon-* tools are read-only lookups and stay allowed unless named in block_text.
]]

local NS = _NS

local KEY_PLAN = "plan_mode"
local KEY_ITEMS = "todo_items"
local KEY_NEXT = "todo_next_id"

local TOGGLE_KEY = "todo-plan:toggle"
local OVERLAY_KEY = "todo-plan:todo"

local STATUSES = { pending = true, in_progress = true, completed = true }

local LIST_MARK = "Current todo list"
local EMPTY_TEXT = "The todo list is now empty. Do not recreate items unless the user asks."
local ON_MARK = "Plan mode is ON"
local OFF_TEXT = "Plan mode is OFF. All tools are available again. If there is a todo list, use the todo tool to mark the current step in_progress and close finished steps with complete."

local PLAN_ON_TEXT = [==[Plan mode is ON. Until the user approves a plan you may only investigate and plan: tools that change files, run processes, write memory, change settings or addons are blocked, and a blocked call returns a reason instead of running.
While plan mode is on:
- Read, search and inspect as much as you need. The addon-* tools (addon-search, addon-list_available, addon-info, addon-use) stay available, so look up skills, sub-agents and tools freely.
- Do not maintain the todo list yet.
- When the plan is ready, call plan-propose with summary (a short context) and steps (an ordered list of concrete steps).
- The user approves the plan or rejects it with a comment. On approval plan mode turns off, the steps become the todo list, and you continue with the first step.
- If the plan is rejected, revise it and call plan-propose again. Keep the plan short and concrete.]==]

local DEFAULT_REASON = "Plan mode is on: only read-only tools are allowed, so the {0} call was blocked. Investigate with read tools and put the action into the plan instead."
local DEFAULT_ALLOW = "todo, plan-propose"

-- Behaviours that do not change anything; a call is allowed in plan mode only when all of its
-- behaviours are here.
local READ_ONLY = {
	["file-read"] = true,
	["directory-read"] = true,
	["database-read"] = true,
	["semantic-memory-read"] = true,
	["clipboard-read"] = true,
	["internet-access"] = true,
	["access-outside-workdir"] = true,
	["read-secrets"] = true,
	["user-interaction"] = true,
	["long-running-task"] = true,
}

local STRINGS = {
	rail_label = { "Plan mode", ["ru-RU"] = "План-режим" },
	rail_tip = {
		"Plan mode blocks tools that change anything. Click to toggle.",
		["ru-RU"] = "План-режим блокирует инструменты, которые что-то меняют. Клик - переключить.",
	},
	chip_on = { "Plan mode: ON", ["ru-RU"] = "План-режим: ВКЛ" },
	chip_off = { "Plan mode: OFF", ["ru-RU"] = "План-режим: выкл" },
	overlay_title = { "Todo", ["ru-RU"] = "Todo-лист" },
	placeholder = { "New item", ["ru-RU"] = "Новый пункт" },
	add = { "Add", ["ru-RU"] = "Добавить" },
	apply = { "OK", ["ru-RU"] = "ОК" },
	remove = { "X", ["ru-RU"] = "X" },
	apply_tip = { "Save the edited text", ["ru-RU"] = "Сохранить изменённый текст" },
	remove_tip = { "Remove the item", ["ru-RU"] = "Удалить пункт" },
}

local RAIL_AXAML = [==[
<ToggleButton xmlns="https://github.com/avaloniaui"
              Content="{Binding label}"
              IsChecked="{Binding isOn, Mode=TwoWay}"
              Classes="solid"
              CornerRadius="{DynamicResource RadiusPill}"
              Padding="8,2"
              FontSize="{DynamicResource FontSizeS}"
              VerticalAlignment="Center"
              ToolTip.Tip="{Binding tooltip}" />
]==]

local TODO_AXAML = [==[
<StackPanel xmlns="https://github.com/avaloniaui" Spacing="6" Margin="4">
	<TextBlock Text="{Binding progress}" FontWeight="SemiBold" />
	<ItemsControl ItemsSource="{Binding items}">
		<ItemsControl.ItemTemplate>
			<DataTemplate>
				<Grid ColumnDefinitions="Auto,*,Auto,Auto" Margin="0,2,0,2">
					<CheckBox IsChecked="{Binding done}" Command="{Binding toggle}" VerticalAlignment="Center" />
					<TextBox Grid.Column="1" Text="{Binding text, Mode=TwoWay}" Margin="4,0,0,0" VerticalAlignment="Center" />
					<Button Grid.Column="2" Classes="ghost" Command="{Binding apply}" Content="{Binding applyLabel}" ToolTip.Tip="{Binding applyTip}" Margin="4,0,0,0" />
					<Button Grid.Column="3" Classes="ghost" Command="{Binding remove}" Content="{Binding removeLabel}" ToolTip.Tip="{Binding removeTip}" />
				</Grid>
			</DataTemplate>
		</ItemsControl.ItemTemplate>
	</ItemsControl>
	<Grid ColumnDefinitions="*,Auto" Margin="0,4,0,0">
		<TextBox Grid.Column="0" Text="{Binding newText, Mode=TwoWay}" Watermark="{Binding placeholder}" VerticalAlignment="Center" />
		<Button Grid.Column="1" Classes="accent" Command="{Binding add}" Content="{Binding addLabel}" Margin="4,0,0,0" />
	</Grid>
</StackPanel>
]==]

local ui = {
	railVm = nil,
	todoVm = nil,
	todoClosed = false,
	localeReg = nil,
}

local function trim(text)
	return tostring(text or ""):match("^%s*(.-)%s*$") or ""
end

local function L(key, ...)
	local map = STRINGS[key]
	if not map then
		return key
	end
	return dass.locale.get(map, ...) or map[1] or ""
end

local function fill(template, value)
	return (tostring(template):gsub("{0}", function() return tostring(value) end))
end

local function load_items()
	local raw = store.chat.get(KEY_ITEMS)
	local out = {}
	if type(raw) == "table" then
		for i = 1, #raw do
			local it = raw[i]
			if type(it) == "table" then
				out[#out + 1] = {
					id = tonumber(it.id) or i,
					text = tostring(it.text or ""),
					status = STATUSES[it.status] and it.status or "pending",
				}
			end
		end
	end
	return out
end

local function save_items(items)
	store.chat.set(KEY_ITEMS, items)
end

local function next_id()
	local n = tonumber(store.chat.get(KEY_NEXT)) or 1
	store.chat.set(KEY_NEXT, n + 1)
	return n
end

local function mark(status)
	if status == "completed" then
		return "[x]"
	end
	if status == "in_progress" then
		return "[~]"
	end
	return "[ ]"
end

local function render_list(items)
	local lines = {}
	lines[#lines + 1] = LIST_MARK .. " (change it with the todo tool; mark the step you are working on in_progress and close finished steps with complete):"
	for _, it in ipairs(items) do
		lines[#lines + 1] = string.format("#%d %s %s", it.id, mark(it.status), it.text)
	end
	return table.concat(lines, "\n")
end

-- The counter is built from the number pair only, so a language switch never changes a stored view model.
local function progress_pair(items)
	local done = 0
	for _, it in ipairs(items) do
		if it.status == "completed" then
			done = done + 1
		end
	end
	return string.format("%d/%d", done, #items)
end

function NS.is_plan_mode()
	return store.chat.get(KEY_PLAN) == true
end

function NS.items()
	return load_items()
end

function NS.list_text()
	local items = load_items()
	if #items == 0 then
		return ""
	end
	return render_list(items)
end

function NS.add_item(text)
	local clean = trim(text)
	if clean == "" then
		return nil
	end
	local items = load_items()
	local item = { id = next_id(), text = clean, status = "pending" }
	items[#items + 1] = item
	save_items(items)
	NS.refresh()
	return item
end

function NS.set_item_text(id, text)
	local clean = trim(text)
	if clean == "" then
		return false
	end
	local items = load_items()
	for _, it in ipairs(items) do
		if it.id == id then
			it.text = clean
			save_items(items)
			NS.refresh()
			return true
		end
	end
	return false
end

function NS.set_item_status(id, status)
	if not STATUSES[status] then
		return false
	end
	local items = load_items()
	for _, it in ipairs(items) do
		if it.id == id then
			it.status = status
			save_items(items)
			NS.refresh()
			return true
		end
	end
	return false
end

function NS.update_item(id, text, status)
	if status ~= nil and not STATUSES[status] then
		return false
	end
	local has_text = type(text) == "string" and trim(text) ~= ""
	if not has_text and status == nil then
		return false
	end
	local items = load_items()
	for _, it in ipairs(items) do
		if it.id == id then
			if has_text then
				it.text = trim(text)
			end
			if status ~= nil then
				it.status = status
			end
			save_items(items)
			NS.refresh()
			return true
		end
	end
	return false
end

function NS.toggle_done(id)
	local items = load_items()
	for _, it in ipairs(items) do
		if it.id == id then
			it.status = (it.status == "completed") and "pending" or "completed"
			save_items(items)
			NS.refresh()
			return true
		end
	end
	return false
end

function NS.remove_item(id)
	local items = load_items()
	for i, it in ipairs(items) do
		if it.id == id then
			table.remove(items, i)
			save_items(items)
			NS.refresh()
			return true
		end
	end
	return false
end

function NS.clear_items()
	save_items({})
	NS.refresh()
end

function NS.replace_with_steps(steps)
	local items = {}
	for _, step in ipairs(steps or {}) do
		local clean = trim(step)
		if clean ~= "" then
			items[#items + 1] = { id = next_id(), text = clean, status = "pending" }
		end
	end
	save_items(items)
	NS.refresh()
	return #items
end

function NS.set_plan_mode(on)
	store.chat.set(KEY_PLAN, on == true)
	NS.refresh()
end

function NS.toggle_plan_mode()
	local on = not NS.is_plan_mode()
	NS.set_plan_mode(on)
	return on
end

function NS.chip_text(on)
	return on and L("chip_on") or L("chip_off")
end

function NS.plan_mode_context(previous)
	if NS.is_plan_mode() then
		return PLAN_ON_TEXT
	end
	if type(previous) == "string" and previous:find(ON_MARK, 1, true) then
		return OFF_TEXT
	end
	return nil
end

function NS.todo_context(previous)
	local items = load_items()
	if #items > 0 then
		return render_list(items)
	end
	if type(previous) == "string" and previous:find(LIST_MARK, 1, true) then
		return EMPTY_TEXT
	end
	return nil
end

function NS.parse_names(text)
	local out = {}
	if type(text) == "table" then
		for _, value in ipairs(text) do
			local name = trim(value)
			if name ~= "" then
				out[#out + 1] = name
			end
		end
	elseif type(text) == "string" then
		for part in text:gmatch("[^,%s]+") do
			out[#out + 1] = part
		end
	end
	return out
end

function NS.plan_call_denial(tool, behaviours, allow_text, block_text, reason_text)
	local name = trim(tool)
	local template = (type(reason_text) == "string" and trim(reason_text) ~= "") and reason_text or DEFAULT_REASON
	if type(allow_text) ~= "string" then
		allow_text = DEFAULT_ALLOW
	end

	for _, allowed in ipairs(NS.parse_names(allow_text)) do
		if allowed == name then
			return nil
		end
	end
	for _, blocked in ipairs(NS.parse_names(block_text)) do
		if blocked == name then
			return fill(template, name)
		end
	end

	-- The addon-* family only looks addons up, so it never changes anything.
	if name:sub(1, 6) == "addon-" then
		return nil
	end

	if type(behaviours) ~= "table" or #behaviours == 0 then
		return fill(template, name)
	end
	for _, behaviour in ipairs(behaviours) do
		local normal = tostring(behaviour):lower():gsub("_", "-")
		if not READ_ONLY[normal] then
			return fill(template, name)
		end
	end
	return nil
end

local function build_item_vms(items)
	local out = {}
	for i, it in ipairs(items) do
		local id = it.id
		out[i] = {
			id = id,
			text = it.text,
			done = it.status == "completed",
			status = it.status,
			applyLabel = L("apply"),
			applyTip = L("apply_tip"),
			removeLabel = L("remove"),
			removeTip = L("remove_tip"),
			toggle = function(self)
				local item_id = tonumber(self and self.id) or id
				NS.toggle_done(item_id)
			end,
			apply = function(self)
				local item_id = tonumber(self and self.id) or id
				local text = self and self.text or nil
				if text ~= nil then
					NS.set_item_text(item_id, text)
				end
			end,
			remove = function(self)
				local item_id = tonumber(self and self.id) or id
				NS.remove_item(item_id)
			end,
		}
	end
	return out
end

local function mount_todo(items)
	local vm = {
		progress = progress_pair(items),
		placeholder = L("placeholder"),
		addLabel = L("add"),
		newText = "",
		items = build_item_vms(items),
		add = function(self)
			local text = tostring(self and self.newText or "")
			if trim(text) ~= "" then
				self:set("newText", "")
				NS.add_item(text)
			end
		end,
	}
	local control = dass.ui.create_control(TODO_AXAML, vm)
	ui.todoVm = vm
	dass.chat.append_data(control, {
		surface = "overlay",
		title = L("overlay_title"),
		icon = "FormatListChecks",
		closeable = true,
		replacement_key = OVERLAY_KEY,
	})
end

local function refresh_todo()
	local items = load_items()
	if #items == 0 then
		if dass.chat.has_data(OVERLAY_KEY) then
			pcall(dass.chat.remove_data, OVERLAY_KEY)
		end
		ui.todoVm = nil
		ui.todoClosed = false
		return
	end
	if ui.todoVm ~= nil and not dass.chat.has_data(OVERLAY_KEY) then
		-- The user closed the window; it stays closed until the list goes empty and returns.
		ui.todoVm = nil
		ui.todoClosed = true
		return
	end
	if ui.todoClosed then
		return
	end
	if ui.todoVm == nil then
		mount_todo(items)
		return
	end
	ui.todoVm:set("progress", progress_pair(items))
	ui.todoVm:set("items", build_item_vms(items))
end

local function refresh_rail()
	local vm = ui.railVm
	if vm == nil then
		return
	end
	local on = NS.is_plan_mode()
	if vm.isOn ~= on then
		vm:set("isOn", on)
	end
	vm:set("label", L("rail_label"))
	vm:set("tooltip", L("rail_tip"))
end

function NS.refresh()
	refresh_rail()
	if dass.chat then
		refresh_todo()
	end
end

local function mount_toggle()
	local vm = {
		isOn = NS.is_plan_mode(),
		label = L("rail_label"),
		tooltip = L("rail_tip"),
	}
	-- A revived function has no upvalues, so it goes through the namespace at call time.
	vm.__changed = function(self, name, old, new)
		if name ~= "isOn" or old == new then
			return
		end
		if todoplan ~= nil then
			todoplan.set_plan_mode(new == true)
		end
	end
	local control = dass.ui.create_control(RAIL_AXAML, vm)
	ui.railVm = vm
	dass.chat.append_data(control, {
		surface = "rail",
		horizontal = "left",
		vertical = "top",
		replacement_key = TOGGLE_KEY,
	})
end

local function mount_chat_ui()
	if dass.chat then
		mount_toggle()
		NS.refresh()
	end
	if dass.locale then
		ui.localeReg = dass.locale.on_changed(function()
			NS.refresh()
		end)
	end
end

mount_chat_ui()

local function cleanup(is_disable)
	if ui.localeReg then
		pcall(function() ui.localeReg:cancel() end)
		ui.localeReg = nil
	end
	if is_disable and dass.chat then
		pcall(dass.chat.remove_data, TOGGLE_KEY)
		pcall(dass.chat.remove_data, OVERLAY_KEY)
		ui.railVm = nil
		ui.todoVm = nil
	end
end

return cleanup
