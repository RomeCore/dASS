--[[
name: confirm-all-guard
description: "Approves tool calls that wait for user confirmation while approve-all mode is on."
hook-type: tool.confirm.*.ask
execution-flow: sequential
timeout: 2000
]]

if nofiles == nil then
	return previous
end

if not nofiles.is_confirm_all_mode() then
	return previous
end

if type(previous) == "table" and (previous.decision == "disallow" or previous.decision == "error") then
	return previous
end

return {
	decision = "allow",
	reason = nofiles.confirm_all_reason(),
}
