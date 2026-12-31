--[[
name: no-files-guard
description: "Blocks tool calls that touch files, run processes or edit addons while no-files mode is on, so the assistant works without the filesystem."
hook-type: tool.start.*
execution-flow: sequential
timeout: 2000
params-schema:
  allow: { type: 'textbox/string', title: Always allowed, description: "Comma-separated tool names allowed in no-files mode.", default: '' }
  block: { type: 'textbox/string', title: Always blocked, description: "Comma-separated tool names blocked in no-files mode.", default: '' }
  reason: { type: 'textbox/string', title: Block reason, description: "Text the model reads when a call is blocked. {0} is the tool name.", default: 'No-files mode is on: tools that touch files, run processes or edit addons are blocked, so the {0} call was blocked. Answer from the conversation and the tools that do not touch files, or tell the user to switch no-files mode off to work with files.' }
]]

local p = payload or {}

if nofiles == nil then
	return previous
end

if not nofiles.is_no_files_mode() then
	return previous
end

-- Only what the model started is blocked; the user's own /tool: and chat-restart stay free.
local source = tostring(p.source or "")
if source ~= "chat-run" and source ~= "agent-task" then
	return previous
end

if type(previous) == "table" and previous.decision == "disallow" then
	return previous
end

local reason = nofiles.call_denial(
	tostring(p.tool or ""),
	p.behaviour,
	params and params.allow,
	params and params.block,
	params and params.reason)

if reason ~= nil then
	return { decision = "disallow", reason = reason }
end

return previous
