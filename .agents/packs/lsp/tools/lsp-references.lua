--[[
title: LSP references
description: Lists every use of a symbol across the whole solution through a language server - semantically, not as a text grep - matches inside comments and strings do not count, generics and overloads are resolved, and the declaration is marked apart from the uses. Target it by name ("ToolBehaviour.None", "ChatExecutionService", a method name) or by a file and a line. Use it before renaming, changing or deleting a member to see exactly what depends on it, and to answer "who calls this" where a grep would drown in look-alikes.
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
      "symbol": {
        "type": "string",
        "description": "Name of the symbol, optionally container-qualified as the editor shows it: \"ToolBehaviour.None\", \"lsp.ensure\", \"ChatExecutionService\". A bare member name is accepted when it is unambiguous; an ambiguous one comes back as the candidate list to choose from.",
        "main": true
      },
      "path": {
        "type": "string",
        "kind": "file",
        "description": "Target a declaration by position instead of by name: the file that declares it."
      },
      "line": {
        "type": "integer",
        "description": "The 1-based line of the declaration, used together with `path`. Any line inside the member works - the identifier is resolved from the file's own symbol tree."
      },
      "includeDeclaration": {
        "type": "boolean",
        "description": "Also return the declaration itself, marked as such (default false - uses only)."
      },
      "root": {
        "type": "string",
        "kind": "directory",
        "description": "Solution folder to ask about (default: the working directory). Set it to query a repository that is not the session's own; `path` is then read from it."
      },
      "start": {
        "type": "integer",
        "description": "How many references to skip before the returned page (default 0, so the offset is 0-based). The answer names the offset to pass next, so a long list can be read page by page."
      },
      "limit": {
        "type": "integer",
        "description": "Maximum number of reference lines to return (default 200). The answer says how many were cut and where the next page starts."
      },
      "refresh": {
        "type": "boolean",
        "description": "Announce the files that changed on disk to the language server first, so a reference added in a new or edited file is counted and a removed one disappears - no solution reload. Cheap. Use it after you changed files yourself."
      }
    },
    "additionalProperties": false
  }
]]
local args = tool_args or {}
local res = dass.tool.current_call()

-- A field the caller left out arrives as a null value rather than nil, so every read is by type.
local symbol = ""
if type(args.symbol) == "string" then symbol = args.symbol end
local path = ""
if type(args.path) == "string" then path = args.path end
local root = ""
if type(args.root) == "string" then root = args.root end
local line = nil
if type(args.line) == "number" then line = math.floor(args.line) end
local includeDeclaration = args.includeDeclaration == true
local limit = 200
if type(args.limit) == "number" and args.limit > 0 then limit = math.floor(args.limit) end
local start = 0
if type(args.start) == "number" and args.start > 0 then start = math.floor(args.start) end

local options = { symbol = symbol, path = path, line = line, include_declaration = includeDeclaration }
if root ~= "" then options.root = root end

if type(lsp) ~= "table" or type(lsp.references) ~= "function" then
	res.status_icon = "AlertCircle"; res.status_title = "The lsp script is not loaded"
	res:write("**Error:** the `lsp` Lua script is disabled or failed to load - enable it in Settings -> Scripts (kind scripts/lua), then run `/addon-reload`.")
	res:complete(false)
	return
end

if symbol == "" and path == "" then
	res.status_icon = "AlertCircle"; res.status_title = "Nothing to look for"
	res:write("**Error:** pass `symbol`, or `path` together with `line`.")
	res:complete(false)
	return
end

if args.refresh == true then
    local report, refreshError = await lsp.refresh(options)
    if not report then
        res:write("note: the file changes were not announced - " .. tostring(refreshError))
    elseif report.total > 0 then
        res:write(string.format("announced %d created, %d changed, %d deleted (%s)", report.created, report.changed, report.deleted, report.source))
    end
end

res.status_icon = "Code"; res.status_title = "Resolving the symbol..."

local locations, meta = await lsp.references(options)
if not locations then
	res.status_icon = "AlertCircle"; res.status_title = "The language server could not resolve it"
	res:write("**Error:** " .. tostring(meta))
	res:complete(false)
	return
end

local header = string.format("%d references to %s [%s]", #locations, tostring(meta.symbol), tostring(meta.kind_name))
if includeDeclaration then header = header .. ", declaration included" end

if #locations == 0 then
    res.status_icon = "Check"; res.status_title = "No references"
    res:write(header .. "\nNothing uses it.")
    res:complete(true)
    return
end

if start >= #locations then
    res.status_icon = "AlertCircle"; res.status_title = "Start is past the end"
    res:write(string.format("%s has %d references - `start` = %d is past the end of the list.", tostring(meta.symbol), #locations, start))
    res:complete(false)
    return
end

local shown = math.min(#locations - start, limit)
if start > 0 or shown < #locations then
    header = header .. string.format("\nshowing %d-%d", start + 1, start + shown)
end
local lines = { header }
for i = start + 1, start + shown do
	local location = locations[i]
	local entry = string.format("%s:%d", location.path, (location.line or 0) + 1)
	if location.text and location.text ~= "" then entry = entry .. "  " .. location.text end
	if location.is_declaration then entry = entry .. "   <- declaration" end
	lines[#lines + 1] = entry
end
if #locations > start + shown then
    lines[#lines + 1] = string.format("... %d more, continue with `start` = %d", #locations - start - shown, start + shown)
end

res:write(table.concat(lines, "\n"))
res.structured = {
	symbol = meta.symbol,
	kind = meta.kind_name,
	path = meta.path,
	line = meta.line,
	count = #locations,
	start = start,
	shown = shown,
	include_declaration = includeDeclaration,
	root = meta.root,
}
res.status_icon = "Check"; res.status_title = string.format("%d-%d of %d references", start + 1, start + shown, #locations)
res:complete(true)
