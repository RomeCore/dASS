--[[
name: no-files
title: No Files & Confirm Modes helpers
description: Shared state and the input-rail toggles for the no-files, approve-all and deny-all modes.
namespace: nofiles
dependencies:
  - dass
  - dass-chat
  - dass-ui
  - dass-locale
  - store
  - string
  - table
manuals: |
  --- nofiles - mutually exclusive chat modes

  FUNCTIONS:

  --- nofiles.mode() -> string or nil
    The active mode of this chat: "no-files", "confirm-all", "deny-all" or nil when none is on.

  --- nofiles.set_mode(name) / nofiles.toggle_mode(name)
    Turns one mode on (turning the others off) or clears the mode with nil/"none".

  --- nofiles.is_no_files_mode() -> boolean
  --- nofiles.is_confirm_all_mode() -> boolean
  --- nofiles.is_deny_all_mode() -> boolean
    Whether that mode is on in this chat.

  --- nofiles.set_no_files_mode(on) / nofiles.toggle_no_files_mode() -> boolean
    Turns no-files mode on or off and refreshes the toggles on the input rail.

  --- nofiles.no_files_context(previous) -> string or nil
    The supersede text for the no-files prompt context; nil means no stamp.

  --- nofiles.call_denial(tool, behaviours, allow_text, block_text, reason_text) -> string or nil
    The reason a tool call is blocked while no-files mode is on, or nil when the call is allowed.

  --- nofiles.confirm_all_reason() -> string
  --- nofiles.deny_all_reason() -> string
    The localized reason the confirm-all and deny-all hooks answer with.
]]

-- _NS is bound only while the chunk loads; functions called later reach the namespace through this local.
local NS = _NS

local KEY_MODE = "no-files:mode"
local TOGGLE_KEY = "no-files:toggle"

local MODE_NONE = "none"
local MODE_NO_FILES = "no-files"
local MODE_CONFIRM_ALL = "confirm-all"
local MODE_DENY_ALL = "deny-all"

local ON_MARK = "No-files mode is ON"
local OFF_TEXT = "No-files mode is OFF. Tools that read or write files are available again."

local ON_TEXT = [==[No-files mode is ON. Until the user turns it off, tools that touch files are blocked, and a blocked call returns a reason instead of running. That covers filesystem tools, shells, terminal and external processes, and the tools that write addon, prompt or script files.
While no-files mode is on:
- Do not try to read, list, search, create, edit or delete files.
- Do not run shells, scripts or external processes, and do not edit addons, prompts or scripts.
- Answer from the conversation itself and from tools that do not touch files.
- If the task needs a file, tell the user that no-files mode is on and that they can switch it off with the toggle on the input rail.]==]

local DEFAULT_REASON = "No-files mode is on: tools that touch files, run processes or edit addons are blocked, so the {0} call was blocked. Answer from the conversation and the tools that do not touch files, or tell the user to switch no-files mode off to work with files."

-- Behaviour flags that mean the tool can touch files: filesystem itself, processes and scripts, and addon writes.
local BLOCKED_BEHAVIOURS = {
	["file-directory-create"] = true,
	["file-read"] = true,
	["file-edit"] = true,
	["file-delete"] = true,
	["directory-read"] = true,
	["directory-edit"] = true,
	["directory-delete"] = true,
	["access-outside-workdir"] = true,
	["workdir-change"] = true,
	-- Shells, terminals, Python and lua-execute can read and write files through code.
	["execute-external-process"] = true,
	["run-terminal"] = true,
	["possibly-unexpected"] = true,
	-- Addon editing writes files on disk.
	["addon-pack-edit"] = true,
	["prompt-edit"] = true,
	["script-edit"] = true,
}

local STRINGS = {
	rail_label = { "No files", ["ru-RU"] = "Без файлов" },
	rail_tip = {
		"No-files mode blocks tools that touch files, run processes or edit addons. Click to toggle.",
		["ru-RU"] = "Режим «без файлов» блокирует инструменты, которые трогают файлы, запускают процессы или меняют аддоны. Клик - переключить.",
	},
	confirm_all_label = { "Approve all", ["ru-RU"] = "Подтверждать всё" },
	confirm_all_tip = {
		"Approve every pending tool confirmation automatically while this is on. Click to toggle.",
		["ru-RU"] = "Автоматически подтверждать все запросы подтверждения инструментов в этом чате. Клик - переключить.",
	},
	deny_all_label = { "Deny all", ["ru-RU"] = "Отклонять всё" },
	deny_all_tip = {
		"Refuse every pending tool confirmation automatically while this is on. Click to toggle.",
		["ru-RU"] = "Автоматически отклонять все запросы подтверждения инструментов в этом чате. Клик - переключить.",
	},
	confirm_all_reason = {
		"Approve all is on in the chat input rail.",
		["ru-RU"] = "Подтверждать всё включено в панели ввода чата.",
	},
	deny_all_reason = {
		"Deny all is on in the chat input rail.",
		["ru-RU"] = "Отклонять всё включено в панели ввода чата.",
	},
}

local RAIL_AXAML = [==[
<StackPanel xmlns="https://github.com/avaloniaui" Orientation="Horizontal" Spacing="4">
	<ToggleButton Content="{Binding noFilesLabel}"
	              IsChecked="{Binding noFiles, Mode=TwoWay}"
	              Classes="solid"
	              CornerRadius="{DynamicResource RadiusPill}"
	              Padding="8,2"
	              FontSize="{DynamicResource FontSizeS}"
	              VerticalAlignment="Center"
	              ToolTip.Tip="{Binding noFilesTip}" />
	<ToggleButton Content="{Binding confirmAllLabel}"
	              IsChecked="{Binding confirmAll, Mode=TwoWay}"
	              Classes="solid"
	              CornerRadius="{DynamicResource RadiusPill}"
	              Padding="8,2"
	              FontSize="{DynamicResource FontSizeS}"
	              VerticalAlignment="Center"
	              ToolTip.Tip="{Binding confirmAllTip}" />
	<ToggleButton Content="{Binding denyAllLabel}"
	              IsChecked="{Binding denyAll, Mode=TwoWay}"
	              Classes="solid"
	              CornerRadius="{DynamicResource RadiusPill}"
	              Padding="8,2"
	              FontSize="{DynamicResource FontSizeS}"
	              VerticalAlignment="Center"
	              ToolTip.Tip="{Binding denyAllTip}" />
</StackPanel>
]==]

local ui = {
	railVm = nil,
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

local function normalize_mode(name)
	if name == MODE_NO_FILES or name == MODE_CONFIRM_ALL or name == MODE_DENY_ALL then
		return name
	end
	return MODE_NONE
end

function NS.mode()
	local value = store.chat.get(KEY_MODE)
	if value == MODE_NO_FILES or value == MODE_CONFIRM_ALL or value == MODE_DENY_ALL then
		return value
	end
	return nil
end

function NS.set_mode(name)
	store.chat.set(KEY_MODE, normalize_mode(name))
	NS.refresh()
end

function NS.toggle_mode(name)
	if NS.mode() == name then
		NS.set_mode(nil)
		return false
	end
	NS.set_mode(name)
	return true
end

function NS.is_no_files_mode()
	return NS.mode() == MODE_NO_FILES
end

function NS.is_confirm_all_mode()
	return NS.mode() == MODE_CONFIRM_ALL
end

function NS.is_deny_all_mode()
	return NS.mode() == MODE_DENY_ALL
end

function NS.set_no_files_mode(on)
	if on == true then
		NS.set_mode(MODE_NO_FILES)
	elseif NS.is_no_files_mode() then
		NS.set_mode(nil)
	end
end

function NS.toggle_no_files_mode()
	return NS.toggle_mode(MODE_NO_FILES)
end

function NS.confirm_all_reason()
	return L("confirm_all_reason")
end

function NS.deny_all_reason()
	return L("deny_all_reason")
end

function NS.no_files_context(previous)
	if NS.is_no_files_mode() then
		return ON_TEXT
	end
	if type(previous) == "string" and previous:find(ON_MARK, 1, true) then
		return OFF_TEXT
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

function NS.call_denial(tool, behaviours, allow_text, block_text, reason_text)
	local name = trim(tool)
	local template = (type(reason_text) == "string" and trim(reason_text) ~= "") and reason_text or DEFAULT_REASON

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

	if type(behaviours) ~= "table" then
		return nil
	end
	for _, behaviour in ipairs(behaviours) do
		local normal = tostring(behaviour):lower():gsub("_", "-")
		if BLOCKED_BEHAVIOURS[normal] then
			return fill(template, name)
		end
	end
	return nil
end

local function refresh_rail()
	local vm = ui.railVm
	if vm == nil then
		return
	end
	local mode = NS.mode()
	local no_files = mode == MODE_NO_FILES
	local confirm_all = mode == MODE_CONFIRM_ALL
	local deny_all = mode == MODE_DENY_ALL
	if vm.noFiles ~= no_files then
		vm:set("noFiles", no_files)
	end
	if vm.confirmAll ~= confirm_all then
		vm:set("confirmAll", confirm_all)
	end
	if vm.denyAll ~= deny_all then
		vm:set("denyAll", deny_all)
	end
	vm:set("noFilesLabel", L("rail_label"))
	vm:set("noFilesTip", L("rail_tip"))
	vm:set("confirmAllLabel", L("confirm_all_label"))
	vm:set("confirmAllTip", L("confirm_all_tip"))
	vm:set("denyAllLabel", L("deny_all_label"))
	vm:set("denyAllTip", L("deny_all_tip"))
end

function NS.refresh()
	refresh_rail()
end

local function mount_toggle()
	local mode = NS.mode()
	local vm = {
		noFiles = mode == MODE_NO_FILES,
		confirmAll = mode == MODE_CONFIRM_ALL,
		denyAll = mode == MODE_DENY_ALL,
		noFilesLabel = L("rail_label"),
		noFilesTip = L("rail_tip"),
		confirmAllLabel = L("confirm_all_label"),
		confirmAllTip = L("confirm_all_tip"),
		denyAllLabel = L("deny_all_label"),
		denyAllTip = L("deny_all_tip"),
	}
	-- A revived function has no upvalues, so it goes through the namespace at call time.
	-- The modes are exclusive: turning one on turns the other two off, unchecking the active one clears the mode.
	vm.__changed = function(self, name, old, new)
		if old == new then
			return
		end
		local target = nil
		if name == "noFiles" then
			target = "no-files"
		elseif name == "confirmAll" then
			target = "confirm-all"
		elseif name == "denyAll" then
			target = "deny-all"
		else
			return
		end
		if nofiles == nil then
			return
		end
		if new == true then
			nofiles.set_mode(target)
		elseif nofiles.mode() == target then
			nofiles.set_mode(nil)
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
		ui.railVm = nil
	end
end

return cleanup
