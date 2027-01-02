--[[
name: plan-mode-guard
description: "Blocks tool calls that change anything while plan mode is on, so the agent can only read and plan."
hook-type: tool.start.*
execution-flow: sequential
timeout: 2000
params-schema:
  allow: { type: 'textbox/string', title: Always allowed, description: "Comma-separated tool names allowed in plan mode. The addon-* tools are allowed already.", default: 'todo, plan-propose' }
  block: { type: 'textbox/string', title: Always blocked, description: "Comma-separated tool names blocked in plan mode.", default: '' }
  reason: { type: 'textbox/string', title: Block reason, description: "Text the model reads when a call is blocked. {0} is the tool name.", default: 'Plan mode is on: only read-only tools are allowed, so the {0} call was blocked. Investigate with read tools and put the action into the plan instead.' }
]]

local p = payload or {}

if todoplan == nil then
	return previous
end

if not todoplan.is_plan_mode() then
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

local reason = todoplan.plan_call_denial(
	tostring(p.tool or ""),
	p.behaviour,
	params and params.allow,
	params and params.block,
	params and params.reason)

if reason ~= nil then
	return { decision = "disallow", reason = reason }
end

return previous
