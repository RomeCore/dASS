--[[
name: claude
title: Claude Code
description: Runs Claude Code as a full interactive TUI in a terminal attached to this message and waits for it to exit. Anything typed after the command is seeded into the terminal as the first input. The model answers after Claude Code closes; cancelling the terminal kills the session and stops the answer.
category: Chat
generate: true
model-facing: neutral
argument-schema: '[prompt...]'
]]

-- Claude Code inside dASS: process.run_terminal raises a PTY, the handle is attached to
-- this very message, and the command waits for the TUI to exit. The client is expected to
-- be installed and configured already; this command only launches it.

local msg = dass.command.context.get_message()
if not msg then
	return false
end

-- npm installs two shims on Windows: an extensionless shell script and 'claude.cmd'.
-- CreateProcess only understands the .cmd, so the extensionless file must not win the lookup.
local function resolve()
	for _, name in ipairs({ "claude.cmd", "claude.exe", "claude.bat", "claude" }) do
		local path = process.which(name)
		if path then
			return path
		end
	end
	return nil
end

local exe = resolve()
if not exe then
	msg.error = "Claude Code is not on PATH."
	return false
end

local prompt = command_args.rest
local term, err = process.run_terminal(exe, prompt and { prompt } or nil)
if not term then
	msg.error = err
	return false
end

msg:append_data(term)

try
	local code = await term:wait()
	msg:append_part{ content = term:text(), title = "Terminal contents", icon = "Robot", color = "#cc9c00" }
	if code ~= 0 then
		msg.error = string.format("Claude Code exited with code %d.", code)
		return false
	end
catch _ do
end

return true
