--[[
name: todo
description: "Maintains the chat's todo list. Use it to record the steps of an approved plan and to track progress - mark the step you are working on as in_progress and close finished steps as completed. Every call returns the current list."
argument-schema: |
  {
    "type": "object",
    "properties": {
      "action": {
        "type": "string",
        "enum": ["add", "update", "complete", "reopen", "remove", "clear", "list"],
        "description": "What to do: add a new item, update its text or status, complete it, reopen it, remove it, clear the whole list, or list the items."
      },
      "id": {
        "type": "integer",
        "description": "The item id shown as #<id>. Required for update, complete, reopen and remove."
      },
      "text": {
        "type": "string",
        "description": "The item text. Required for add; for update it replaces the current text."
      },
      "status": {
        "type": "string",
        "enum": ["pending", "in_progress", "completed"],
        "description": "The new status, for update."
      }
    },
    "required": ["action"],
    "additionalProperties": false
  }
icon: FormatListChecks
]]

local call = dass.tool.current_call()
local action = tostring(tool_args.action or ""):lower()

local function fail(message)
	if call then
		call:complete(false)
	end
	print(message)
end

if todoplan == nil then
	fail("The todo-plan Lua script is not loaded, so the todo list is unavailable.")
	return
end

local ok = true
local message = nil

if action == "add" then
	local item = todoplan.add_item(tool_args.text)
	if item == nil then
		ok = false
		message = "add requires a non-empty `text`."
	end
elseif action == "update" then
	local id = tonumber(tool_args.id)
	if id == nil then
		ok = false
		message = "update requires `id`."
	elseif not todoplan.update_item(id, tool_args.text, tool_args.status) then
		ok = false
		message = string.format("No item #%d matches, or `text`/`status` is missing or invalid.", id)
	end
elseif action == "complete" then
	local id = tonumber(tool_args.id)
	if id == nil or not todoplan.set_item_status(id, "completed") then
		ok = false
		message = "complete requires an existing item `id`."
	end
elseif action == "reopen" then
	local id = tonumber(tool_args.id)
	if id == nil or not todoplan.set_item_status(id, "pending") then
		ok = false
		message = "reopen requires an existing item `id`."
	end
elseif action == "remove" then
	local id = tonumber(tool_args.id)
	if id == nil or not todoplan.remove_item(id) then
		ok = false
		message = "remove requires an existing item `id`."
	end
elseif action == "clear" then
	todoplan.clear_items()
elseif action == "list" then
	-- nothing to change
else
	ok = false
	message = "Unknown `action`. Use add, update, complete, reopen, remove, clear or list."
end

if not ok then
	fail(message or "The todo call failed.")
	return
end

local text = todoplan.list_text()
if text == "" then
	print("The todo list is empty.")
else
	print(text)
end

if call then
	call.status_icon = "FormatListChecks"
end
