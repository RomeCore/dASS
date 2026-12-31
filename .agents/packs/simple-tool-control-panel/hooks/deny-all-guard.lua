--[[
name: deny-all-guard
description: "Refuses tool calls that wait for user confirmation while deny-all mode is on."
hook-type: tool.confirm.*.ask
execution-flow: sequential
timeout: 2000
]]

if nofiles == nil then
	return previous
end

if not nofiles.is_deny_all_mode() then
	return previous
end

if type(previous) == "table" and (previous.decision == "disallow" or previous.decision == "error") then
	return previous
end

return {
	decision = "disallow",
	reason = nofiles.deny_all_reason(),
}
