--[[
name: todo-list
kind: supersede
description: "The chat's current todo list and how the model changes it."
timeout: 1000
variability: frequent
]]

if todoplan == nil then
	return
end

local text = todoplan.todo_context(previous)
if text ~= nil then
	print(text)
end
