--[[
title: LSP symbols
description: Finds where a type, method, property or field is declared across the whole solution through a language server, and lists the symbols of one file with their line ranges. Use it instead of grep when you need a declaration site, an outline of a large file, or every member of a type - the server resolves names semantically, so partial names, generics and overloads work and the answer carries real line numbers. An empty query asks the server for its own first page (csharp-ls answers with 100 symbols), which reads as a project-level outline. The first call in a chat spends a few seconds loading the workspace; later calls reuse the same server.
category: Code
approval-level: policy-based
behaviours:
  - execute-external-process
  - file-read
  - directory-read
  - long-running-task
argument-schema: |
  {
    "type": "object",
    "properties": {
      "query": {
        "type": "string",
        "description": "Workspace symbol search: a substring of a symbol name, for example \"ChatExecution\" or \"Registry\". An empty string asks the server for its default first page (csharp-ls: 100 symbols), a project-level outline.",
        "main": true
      },
      "path": {
        "type": "string",
        "kind": "file",
        "description": "Instead of searching the workspace, list the symbols declared in this file, indented by nesting and with their line ranges. Relative paths resolve against the working directory."
      },
      "root": {
        "type": "string",
        "kind": "directory",
        "description": "Solution folder to ask about (default: the working directory). Set it to query a repository that is not the session's own; the server runs there and relative `path` values are read from it."
      },
      "start": {
        "type": "integer",
        "description": "How many symbol lines to skip before the returned page (default 0, so the offset is 0-based). The answer names the offset to pass next."
      },
      "limit": {
        "type": "integer",
        "description": "Maximum number of symbol lines to return (default 200). The answer says how many were cut and where the next page starts."
      },
      "refresh": {
        "type": "boolean",
        "description": "Announce the files that changed on disk to the language server first, so new files get parsed, edited ones are re-read and deleted ones are dropped - no solution reload. Cheap. Use it after you created, edited or deleted files yourself."
      },
      "restart": {
        "type": "boolean",
        "description": "Kill the cached language server and load the workspace again - after adding or removing a project, or when the results look stale."
      }
    },
    "additionalProperties": false
  }
]]
local args = tool_args or {}
local res = dass.tool.current_call()

-- A field the caller left out arrives as a null value rather than nil, so every read is by type.
local query = ""
if type(args.query) == "string" then query = args.query end
local path = ""
if type(args.path) == "string" then path = args.path end
local root = ""
if type(args.root) == "string" then root = args.root end
local options = nil
if root ~= "" then options = { root = root } end
local limit = 200
if type(args.limit) == "number" and args.limit > 0 then limit = math.floor(args.limit) end
local start = 0
if type(args.start) == "number" and args.start > 0 then start = math.floor(args.start) end

if type(lsp) ~= "table" or type(lsp.workspace_symbols) ~= "function" then
	res.status_icon = "AlertCircle"; res.status_title = "The lsp script is not loaded"
	res:write("**Error:** the `lsp` Lua script is disabled or failed to load - enable it in Settings -> Scripts (kind scripts/lua), then run `/addon-reload`.")
	res:complete(false)
	return
end

res.status_icon = "Code"; res.status_title = "Talking to the language server..."

if args.restart == true then
    await lsp.restart(options)
end

if args.refresh == true then
    local report, refreshError = await lsp.refresh(options)
    if not report then
        res:write("note: the file changes were not announced - " .. tostring(refreshError))
    elseif report.total > 0 then
        res:write(string.format("announced %d created, %d changed, %d deleted (%s)", report.created, report.changed, report.deleted, report.source))
    end
end

local function lineRange(row)
	local first = (row.line or 0) + 1
	local last = (row.end_line or row.line or 0) + 1
	if last <= first then return string.format("L%d", first) end
	return string.format("L%d-%d", first, last)
end

if path ~= "" then
	local symbols, meta = await lsp.document_symbols(path, options)
	if not symbols then
		res.status_icon = "AlertCircle"; res.status_title = "The language server refused the request"
		res:write("**Error:** " .. tostring(meta))
		res:complete(false)
		return
	end

	local rows = lsp.flatten(symbols)
	if #rows == 0 then
		res.status_icon = "Check"; res.status_title = "No symbols"
		res:write(string.format("%s declares no symbols.", meta.path))
		res:complete(true)
		return
	end

	if start >= #rows then
		res.status_icon = "AlertCircle"; res.status_title = "Start is past the end"
		res:write(string.format("%s has %d symbols - `start` = %d is past the end of the list.", meta.path, #rows, start))
		res:complete(false)
		return
	end

	local shown = math.min(#rows - start, limit)
	local lines = {
		string.format("%s - %d top-level, %d symbols total", meta.path, #symbols, #rows),
	}
	if start > 0 or shown < #rows then
		lines[#lines + 1] = string.format("showing %d-%d", start + 1, start + shown)
	end
	for i = start + 1, start + shown do
		local row = rows[i]
		lines[#lines + 1] = string.format("%s%s  %s  [%s]",
			string.rep("  ", row.depth), lineRange(row), row.name, row.kind_name)
	end
	if #rows > start + shown then
		lines[#lines + 1] = string.format("... %d more, continue with `start` = %d", #rows - start - shown, start + shown)
	end

	res:write(table.concat(lines, "\n"))
	res.structured = { mode = "document", path = meta.path, count = #rows, start = start, shown = shown, root = meta.root }
	res.status_icon = "Check"; res.status_title = string.format("%d-%d of %d symbols", start + 1, start + shown, #rows)
	res:complete(true)
	return
end

local symbols, meta = await lsp.workspace_symbols(query, options)
if not symbols then
	res.status_icon = "AlertCircle"; res.status_title = "The language server failed"
	res:write("**Error:** " .. tostring(meta))
	res:complete(false)
	return
end

if #symbols == 0 then
	res.status_icon = "Check"; res.status_title = "No match"
	if meta.ready == false then
		res:write(string.format("The workspace in %s is still loading and nothing matched \"%s\". Run the tool again in a few seconds, or raise `ready_timeout_ms` on the lsp script.", meta.root, query))
	else
		res:write(string.format("No symbol matched \"%s\" in %s.", query, meta.root))
	end
	res:complete(true)
	return
end

if start >= #symbols then
    res.status_icon = "AlertCircle"; res.status_title = "Start is past the end"
    res:write(string.format("\"%s\" has %d symbols - `start` = %d is past the end of the list.", query, #symbols, start))
    res:complete(false)
    return
end

local shown = math.min(#symbols - start, limit)
local lines = {
    string.format("%d symbols for \"%s\" (%s)", #symbols, query, meta.server),
}
if start > 0 or shown < #symbols then
    lines[#lines + 1] = string.format("showing %d-%d", start + 1, start + shown)
end
for i = start + 1, start + shown do
	local symbol = symbols[i]
	local label = tostring(symbol.name)
	local container = symbol.container
	if type(container) == "string" and container ~= "" and not label:find(container, 1, true) then
		label = label .. "  (in " .. container .. ")"
	end
	local where = symbol.path or symbol.uri or "?"
	if symbol.line then where = where .. ":" .. (symbol.line + 1) end
	lines[#lines + 1] = string.format("%s  %s  [%s]", where, label, symbol.kind_name)
end
if #symbols > start + shown then
    lines[#lines + 1] = string.format("... %d more, continue with `start` = %d", #symbols - start - shown, start + shown)
end
if meta.ready == false then
	lines[#lines + 1] = "note: the workspace was still loading, the answer may be incomplete"
end

res:write(table.concat(lines, "\n"))
res.structured = { mode = "workspace", query = query, count = #symbols, start = start, shown = shown, root = meta.root }
res.status_icon = "Check"; res.status_title = string.format("%d-%d of %d symbols", start + 1, start + shown, #symbols)
res:complete(true)
