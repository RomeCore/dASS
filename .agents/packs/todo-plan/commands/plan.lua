--[[
name: plan
description: "Toggles plan mode, or turns it on and sends the rest of the message to the model for planning."
argument-schema: '[action] [text...]'
icon: Planner
]]

local raw = tostring(command_args and command_args.raw or ""):match("^%s*(.-)%s*$") or ""
local lower = raw:lower()
local msg = dass.command.context.get_message()

if todoplan == nil then
	error("The todo-plan Lua script is not loaded, so plan mode is unavailable.")
end

local function mark(on)
	if msg then
		msg:append_part({ title = todoplan.chip_text(on), icon = "Planner" })
	end
end

if raw == "" then
	local on = todoplan.toggle_plan_mode()
	mark(on)
	if msg then
		msg.disabled_for_agents = true
	end
	return false
end

if lower == "on" or lower == "off" then
	local on = lower == "on"
	todoplan.set_plan_mode(on)
	mark(on)
	if msg then
		msg.disabled_for_agents = true
	end
	return false
end

-- Any other text is the task to plan: plan mode turns on and the text goes to the model as is.
todoplan.set_plan_mode(true)
mark(true)
if msg then
	msg.content = raw
end
return true
