--[[
name: plan-mode
kind: supersede
description: "Tells the model when plan mode is on and what to do, and announces when it turns off."
timeout: 1000
variability: rare
]]

if todoplan == nil then
	return
end

local text = todoplan.plan_mode_context(previous)
if text ~= nil then
	print(text)
end
