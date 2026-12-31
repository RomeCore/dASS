--[[
name: no-files-mode
kind: supersede
description: "Tells the model whether no-files mode is on and what it means, and announces when it turns off."
timeout: 1000
variability: rare
]]

if nofiles == nil then
	return
end

local text = nofiles.no_files_context(previous)
if text ~= nil then
	print(text)
end
