--[[
name: lsp
title: LSP client
description: Keeps a language server alive for the chat and answers symbol queries over JSON-RPC. Publishes `lsp`.
dependencies: ns$rpc
namespace: lsp
manuals: |
  --- lsp - a language server kept alive for the chat

  One connection per (server name, root), cached in store.session, so the second call in a chat
  reuses the loaded solution instead of paying the load again. The chat's registry closes the server
  when the chat dies: never close it from a cleanup block and never at the end of a tool.

  FUNCTIONS:

  --- async lsp.ensure([options]) -> handle, key | nil, error
    The cached live connection, opened and initialized when there is none.
    options:
      name             string  - connection name, the key in store.session (default "csharp-ls")
      root             string  - workspace root, also the server's cwd (default: the chat's working directory)
      command          array   - argv; a bare executable name in [1] is resolved through PATH
      solution         string  - solution file relative to root, passed to csharp-ls as -s
      stderr           string  - file the server's stderr is appended to (default: a ring buffer on the handle)
      invoke_timeout_ms number - per-request timeout (default 120000)
      ready_timeout_ms number  - how long a query waits for the workspace to load (default 60000)

  --- async lsp.ready([options]) -> boolean, elapsed_ms
    Waits until the server answers workspace/symbol with something, i.e. the workspace is loaded.

  --- async lsp.workspace_symbols(query, [options]) -> symbols, meta | nil, error
    workspace/symbol over the whole workspace. Each symbol: { name, kind, kind_name, container, uri,
    path, full_path, line, character, end_line, end_character } - path is relative to the root, the
    line numbers are 0-based as the protocol sends them. meta: { query, count, ready, root, server }.

  --- async lsp.document_symbols(path, [options]) -> symbols, meta | nil, error
    textDocument/documentSymbol for one file, hierarchical when the server supports it. The path
    resolves against the chat's working directory; entries keep the server's shape (range,
    selectionRange, children) - use lsp.flatten for a flat list.

  --- lsp.flatten(symbols) -> array of { depth, name, kind, kind_name, line, end_line, uri }
    Turns a documentSymbol result, hierarchical or flat, into a list indented by nesting.

  --- async lsp.restart([options]) -> handle, key | nil, error
    Closes the cached connection and opens a fresh one.

  --- async lsp.close([options]) -> boolean
    Closes the cached connection; false when there was none or it was already dead.

  --- lsp.cached([options]) -> handle or nil
    The cached handle, untouched - nil when there is none or it died.

  --- lsp.diagnostics([options]) -> table
    The last publishDiagnostics payload per uri: { [uri] = array of diagnostics }.

  --- lsp.log([options]) -> array of strings
    The server's log and message notifications, oldest first, last 200 kept.

  --- async lsp.resolve_symbol(name, [options]) -> candidate | nil, error
    Resolves a name to one declaration. A qualified name ("ToolBehaviour.None") matches exactly,
    then by the ".name" suffix, then by the last segment of a signature, so the first exact hit wins
    and an ambiguous one comes back as the candidate list in the error.

  --- async lsp.position_of(path, line, [options]) -> position | nil, error
    The identifier position of the deepest symbol whose range covers `line` (1-based). A line with
    nothing on it falls back to the first symbol of the file.

  --- async lsp.references([options]) -> locations, meta | nil, error
    textDocument/references. Target it with `symbol`, or with `path` plus `line`; the position is
    resolved to the identifier first, because a reference query on whitespace or a doc comment
    answers nothing. options:
      symbol                string  - name to resolve, see lsp.resolve_symbol
      path, line            string, number - a declaration position instead of a name (1-based line)
      include_declaration   boolean - include the declaration itself (default false)
    locations: { path, full_path, uri, line, character, end_line, text, is_declaration }, sorted by
    path and line; `text` is the trimmed source line. meta: { symbol, kind_name, path, line,
    include_declaration, count, root, server }.

  --- async lsp.refresh([options]) -> report | nil, error
    Tells the server which files changed on disk through workspace/didChangeWatchedFiles, so a new
    file is parsed, an edited one is re-read and a deleted one is dropped without reloading the
    solution. options:
      paths    string or array - announce exactly these files (a changed one if it exists, a created
               one if the server never saw it, a deleted one if it is gone)
      use_git  boolean - detect the changes with `git status --porcelain` (default true); when the
               root is not a repository the file set is globbed and only created/deleted are found
    report: { created, changed, deleted, total, source, server, root }. Nothing is announced when
    the diff is empty, so calling it after every edit is cheap.

  EXAMPLES:

    local symbols = await lsp.workspace_symbols("ChatExecutionService")
    for _, s in ipairs(symbols) do print(s.path .. ":" .. (s.line + 1) .. " " .. s.name) end

    local tree = await lsp.document_symbols("src/Program.cs")
    for _, row in ipairs(lsp.flatten(tree)) do print(row.name) end
]]

local kindNames = {
	[1] = "File",
	[2] = "Module",
	[3] = "Namespace",
	[4] = "Package",
	[5] = "Class",
	[6] = "Method",
	[7] = "Property",
	[8] = "Field",
	[9] = "Constructor",
	[10] = "Enum",
	[11] = "Interface",
	[12] = "Function",
	[13] = "Variable",
	[14] = "Constant",
	[15] = "String",
	[16] = "Number",
	[17] = "Boolean",
	[18] = "Array",
	[19] = "Object",
	[20] = "Key",
	[21] = "Null",
	[22] = "EnumMember",
	[23] = "Struct",
	[24] = "Event",
	[25] = "Operator",
	[26] = "TypeParameter",
}

local function slash(path)
	return (tostring(path):gsub("\\", "/"))
end

local function trimSlash(path)
	return (path:gsub("/+$", ""))
end

local function isAbsolute(path)
	return path:match("^%a:[/\\]") ~= nil or path:sub(1, 1) == "/"
end

-- A uri is UTF-8 percent-encoded by byte, so a Cyrillic segment survives the round trip.
local function toUri(path)
	local p = slash(path)
	if p:sub(1, 1) ~= "/" then p = "/" .. p end
	p = p:gsub("[^%w%-%._~/:]", function(c)
		return string.format("%%%02X", string.byte(c))
	end)
	return "file://" .. p
end

local function fromUri(uri)
	local p = tostring(uri):gsub("^file://[^/]*", "")
	p = p:gsub("%%(%x%x)", function(hex)
		return string.char(tonumber(hex, 16))
	end)
	if p:match("^/[%a]:/") then p = p:sub(2) end
	return p
end

local function resolve(options)
	if type(options) ~= "table" then options = {} end
	local root = options.root
	if type(root) ~= "string" or root == "" then
		root = fs.abs(".")
	elseif not isAbsolute(root) then
		root = fs.abs(root)
	end
	root = trimSlash(slash(root))
	local name = "csharp-ls"
	if type(options.name) == "string" and options.name ~= "" then name = options.name end
	return {
		name = name,
		root = root,
		key = "lsp:" .. name .. "|" .. root:lower(),
		options = options,
		windows = root:match("^%a:/") ~= nil,
	}
end

local function relative(path, context)
	local p = slash(path)
	if context.windows then
		local foldedPath = p:lower()
		local foldedRoot = context.root:lower()
		if foldedPath:sub(1, #foldedRoot + 1) == foldedRoot .. "/" then
			return p:sub(#foldedRoot + 2)
		end
	elseif p:sub(1, #context.root + 1) == context.root .. "/" then
		return p:sub(#context.root + 2)
	end
	return p
end

local function listFiles(root)
    local ok, entries = pcall(fs.list, root)
    if not ok or type(entries) ~= "table" then return {} end
    return entries
end

-- A folder with several solutions must not resolve to "whatever fs.list returns first": the one
-- named after the folder wins, then the only one, and anything else is left to the server.
local function findSolution(root)
    local found = {}
    for _, entry in ipairs(listFiles(root)) do
        local name = tostring(entry)
        if name:lower():match("%.sln$") then found[#found + 1] = name end
    end
    if #found == 1 then return found[1] end
    local folder = fs.basename(root):lower()
    for _, name in ipairs(found) do
        if name:lower() == folder .. ".sln" then return name end
    end
    return nil
end

local function hasProject(root)
    for _, entry in ipairs(listFiles(root)) do
        local name = tostring(entry):lower()
        if name:match("%.csproj$") or name:match("%.sln$") then return true end
    end
    return false
end

local function defaultArgv(context)
	local options = context.options
	if type(options.command) == "table" and #options.command > 0 then
		local argv = {}
		for i = 1, #options.command do argv[i] = tostring(options.command[i]) end
		if type(options.solution) == "string" and options.solution ~= "" then
			argv[#argv + 1] = "--solution"
			argv[#argv + 1] = options.solution
		end
		return argv
	end
	local executable = process.which("csharp-ls")
	if not executable then
		local home = os.getenv and os.getenv("USERPROFILE")
		if home then
			local candidate = slash(home) .. "/.dotnet/tools/csharp-ls.exe"
			if fs.exists(candidate) then executable = candidate end
		end
	end
	if not executable then
		return nil, "csharp-ls is not in PATH - install it with `dotnet tool install -g csharp-ls`, or pass `command`"
	end
	if not hasProject(context.root) then
		return nil, string.format("no .sln or .csproj in %s - point `root` at the folder of the solution, or pass `command` for another language server", context.root)
	end
	local argv = { executable }
	local solution = options.solution
	if type(solution) ~= "string" or solution == "" then
		solution = findSolution(context.root)
	end
	if solution then
		argv[#argv + 1] = "--solution"
		argv[#argv + 1] = tostring(solution)
	end
	return argv
end

local function pushLine(key, line)
	local lines = store.session.get_or_add(key, {})
	lines[#lines + 1] = line
	if #lines > 200 then table.remove(lines, 1) end
end

-- The peer may ask for settings, for the folder list, or to register a capability. A client that
-- ignores any of these hangs the server, so every one of them is answered.
local function makeRouting(context)
	local logKey = context.key .. ":log"
	local rootUri = toUri(context.root)
	local folderName = fs.basename(context.root)
	return {
		["window/logMessage"] = function(params)
			pushLine(logKey, "[" .. tostring(params.type) .. "] " .. tostring(params.message or ""))
		end,
		["window/showMessage"] = function(params)
			pushLine(logKey, "[show] " .. tostring(params.message or ""))
		end,
		["window/showMessageRequest"] = function()
			return nil
		end,
		["window/workDoneProgress/create"] = function()
			return nil
		end,
		["workspace/configuration"] = function(params)
			local result = {}
			for i = 1, #(params.items or {}) do result[i] = {} end
			return result
		end,
		["workspace/workspaceFolders"] = function()
			return { { uri = rootUri, name = folderName } }
		end,
		["client/registerCapability"] = function()
			return nil
		end,
		["client/unregisterCapability"] = function()
			return nil
		end,
		["textDocument/publishDiagnostics"] = function(params)
			local diagnostics = store.session.get_or_add(context.key .. ":diag", {})
			diagnostics[params.uri] = params.diagnostics
		end,
	}
end

local function initializeParams(context)
	local rootUri = toUri(context.root)
	return {
		-- A language server watches the client's pid to die with it; the chat registry is what really
		-- owns the handle here, so 0 is deliberately a pid that never exists.
		processId = 0,
		clientInfo = { name = "dASS" },
		rootUri = rootUri,
		rootPath = context.root,
		workspaceFolders = { { uri = rootUri, name = fs.basename(context.root) } },
		capabilities = {
			workspace = {
				symbol = { dynamicRegistration = false },
				configuration = true,
				workspaceFolders = true,
			},
			textDocument = {
				documentSymbol = { hierarchicalDocumentSymbolSupport = true, labelSupport = true },
				publishDiagnostics = { relatedInformation = true, versionSupport = true },
				synchronization = { dynamicRegistration = false, didSave = true },
			},
			window = { workDoneProgress = false },
			general = { positionEncodings = { "utf-16" } },
		},
		trace = "off",
	}
end

local function stderrTail(handle, limit)
	local ok, text = pcall(function()
		return handle:stderr()
	end)
	if not ok or type(text) ~= "string" or text == "" then return "" end
	if #text > limit then text = string.sub(text, #text - limit) end
	return "\n--- server stderr ---\n" .. text
end

local async function waitReady(handle, context)
	if store.session.get(context.key .. ":ready") then return true, 0 end
	local started = time.now_ms()
	local deadline = started + (context.options.ready_timeout_ms or 60000)
	while true do
		local ok, result = pcall(function()
			return await handle.invoke("workspace/symbol", { query = "" })
		end)
		if ok and type(result) == "table" and #result > 0 then
			store.session.set(context.key .. ":ready", true)
			return true, time.now_ms() - started
		end
		if not handle.is_alive then return false, time.now_ms() - started end
		if time.now_ms() >= deadline then return false, time.now_ms() - started end
		await task.delay(500)
	end
end

local function normalizeWorkspace(symbols, context)
	local normalized = {}
	for i = 1, #(symbols or {}) do
		local symbol = symbols[i]
		local location = symbol.location or {}
		local range = location.range or symbol.range or {}
		local startPosition = range.start or {}
		local endPosition = range["end"] or {}
		local uri = location.uri or symbol.uri
		local fullPath = nil
		if uri then fullPath = fromUri(uri) end
		normalized[i] = {
			name = symbol.name,
			kind = symbol.kind,
			kind_name = kindNames[symbol.kind] or "Unknown",
			container = symbol.containerName,
			-- A server may hand back its own uri with the spaces raw and then refuse it on the next
			-- request, so the uri is always rebuilt from the path instead of echoed back.
			uri = fullPath and toUri(fullPath) or uri,
			full_path = fullPath,
			path = fullPath and relative(fullPath, context) or uri,
			line = startPosition.line,
			character = startPosition.character,
			end_line = endPosition.line,
			end_character = endPosition.character,
			range = range,
		}
	end
	return normalized
end

-- The set of .cs files under the root, as one glob call: 2k entries take ~20 ms, while a stat per
-- file would take seconds, so mtime is left to git in lsp.refresh.
local function fileSet(context)
    local set = {}
    local ok, entries = pcall(fs.glob, "**/*.cs", context.root, { limit = 0 })
    if not ok or type(entries) ~= "table" then return set end
    for _, entry in ipairs(entries) do
        set[slash(entry.relative)] = true
    end
    return set
end

local async function ensure(options)
	local context = resolve(options)
	local cached = store.session.get(context.key)
	if cached and cached.is_alive then return cached, context.key end
	store.session.set(context.key, nil)
	store.session.set(context.key .. ":ready", nil)

	local argv, argvError = defaultArgv(context)
	if not argv then return nil, argvError end

	local handle, connectError = await rpc.connect("stdio", argv, makeRouting(context), {
		cwd = context.root,
		framing = "content_length",
		stderr = context.options.stderr,
		invoke_timeout_ms = context.options.invoke_timeout_ms or 120000,
	})
	if not handle then
		return nil, "cannot start the language server: " .. tostring(connectError)
	end

	local ok, response = pcall(function()
		return await handle.invoke("initialize", initializeParams(context))
	end)
	if not ok then
		local reason = tostring(response)
		if type(response) == "table" and response.message then reason = tostring(response.message) end
		local tail = stderrTail(handle, 800)
		await handle:close()
		return nil, "initialize failed: " .. reason .. tail
	end
	await handle.notify("initialized", {})
	store.session.set(context.key, handle)
	-- A fresh server already sees the disk as it is, so the baseline is taken here and not at the
	-- first refresh - otherwise every existing file would look newly created.
	store.session.set(context.key .. ":files", fileSet(context))
	return handle, context.key
end

local async function ready(options)
	local context = resolve(options)
	local handle, handleError = await ensure(options)
	if not handle then return false, handleError end
	return await waitReady(handle, context)
end

local async function workspaceSymbols(query, options)
	local context = resolve(options)
	local handle, handleError = await ensure(options)
	if not handle then return nil, handleError end

	local ready = await waitReady(handle, context)
	local search = ""
	if type(query) == "string" then search = query end

	local ok, result = pcall(function()
		return await handle.invoke("workspace/symbol", { query = search })
	end)
	if not ok then
		-- A peer that died between two calls leaves a dead handle behind: reconnect once.
		store.session.set(context.key, nil)
		store.session.set(context.key .. ":ready", nil)
		local retried = await ensure(options)
		if not retried then return nil, tostring(result) end
		local retryOk, retryResult = pcall(function()
			return await retried.invoke("workspace/symbol", { query = search })
		end)
		if not retryOk then
			return nil, tostring(retryResult) .. stderrTail(retried, 800)
		end
		result = retryResult
	end

	local symbols = normalizeWorkspace(result, context)
	return symbols, {
		query = search,
		count = #symbols,
		ready = ready,
		root = context.root,
		server = context.name,
	}
end

local async function documentSymbols(path, options)
	if type(path) ~= "string" or path == "" then return nil, "a path is required" end
	local context = resolve(options)
	-- A relative path is read from the workspace root, which is the working directory unless the
	-- caller pointed the connection at another repository.
	local absolute = path
	if not isAbsolute(absolute) then absolute = context.root .. "/" .. slash(path) end
	absolute = slash(absolute)

	local handle, handleError = await ensure(options)
	if not handle then return nil, handleError end
	await waitReady(handle, context)

	local uri = toUri(absolute)
	local ok, result = pcall(function()
		return await handle.invoke("textDocument/documentSymbol", { textDocument = { uri = uri } })
	end)
	if not ok then
		return nil, tostring(result) .. stderrTail(handle, 800)
	end

	local symbols = result or {}
	return symbols, {
		path = relative(absolute, context),
		uri = uri,
		count = #symbols,
		root = context.root,
		server = context.name,
	}
end

local function flatten(symbols)
	local rows = {}
	local function walk(list, depth)
		for i = 1, #(list or {}) do
			local symbol = list[i]
			local range = symbol.range or (symbol.location and symbol.location.range) or {}
			-- The range of a C# symbol starts at its doc comment; the selection range is the name itself.
			local startPosition = (symbol.selectionRange and symbol.selectionRange.start) or range.start or {}
			local endPosition = range["end"] or {}
			rows[#rows + 1] = {
				depth = depth,
				name = symbol.name,
				kind = symbol.kind,
				kind_name = kindNames[symbol.kind] or "Unknown",
				line = startPosition.line,
				character = startPosition.character,
				end_line = endPosition.line,
				uri = (symbol.location and symbol.location.uri) or symbol.uri,
			}
			walk(symbol.children, depth + 1)
		end
	end
	walk(symbols, 0)
	return rows
end

local function cached(options)
	local context = resolve(options)
	local handle = store.session.get(context.key)
	if handle and handle.is_alive then return handle end
	return nil
end

local async function close(options)
	local context = resolve(options)
	local handle = store.session.get(context.key)
	store.session.set(context.key, nil)
	store.session.set(context.key .. ":ready", nil)
	store.session.set(context.key .. ":files", nil)
	if not handle or not handle.is_alive then return false end
	return await handle:close()
end

local async function restart(options)
	await close(options)
	return await ensure(options)
end

local function diagnostics(options)
	return store.session.get(resolve(options).key .. ":diag")
end

local function log(options)
	return store.session.get(resolve(options).key .. ":log") or {}
end

local function simpleName(name)
	local head = tostring(name):match("^([^%(]+)") or tostring(name)
	local tail = head:match("([^%.:]+)$")
	if tail then return tail end
	return head
end

local async function resolveSymbol(name, options)
	local symbols, meta = await workspaceSymbols(name, options)
	if not symbols then return nil, meta end
	local wanted = tostring(name):lower()
	local wantedLeaf = simpleName(wanted)
	local exact, suffix, leaf = {}, {}, {}
	for _, symbol in ipairs(symbols) do
		local candidate = tostring(symbol.name):lower()
		if candidate == wanted then
			exact[#exact + 1] = symbol
		elseif candidate:sub(-(#wanted + 1)) == "." .. wanted then
			suffix[#suffix + 1] = symbol
		elseif simpleName(candidate) == wantedLeaf then
			leaf[#leaf + 1] = symbol
		end
	end
	local matches = exact
	if #matches == 0 then matches = suffix end
	if #matches == 0 then matches = leaf end
	if #matches == 1 then return matches[1], meta end
	if #matches == 0 then
		return nil, string.format('no symbol matched "%s" in %s', name, meta.root)
	end
	local lines = {}
	for i = 1, math.min(#matches, 10) do
		lines[#lines + 1] = string.format("  %s  %s:%d", matches[i].name, matches[i].path, (matches[i].line or 0) + 1)
	end
	return nil, string.format('%d symbols match "%s"%s - narrow the name, or give `path` and `line`:\n%s',
		#matches, name, #matches > 10 and " (first 10 shown)" or "", table.concat(lines, "\n"))
end

local async function positionOf(path, line, options)
	local symbols, meta = await documentSymbols(path, options)
	if not symbols then return nil, meta end
	local rows = flatten(symbols)
	if #rows == 0 then return nil, string.format("%s declares no symbols", meta.path) end
	local wanted = (tonumber(line) or 1) - 1
	local best = nil
	for _, row in ipairs(rows) do
		if row.line and row.line <= wanted and (row.end_line or row.line) >= wanted then
			if not best or row.depth >= best.depth then best = row end
		end
	end
	if not best then best = rows[1] end
	return {
		uri = meta.uri,
		full_path = fromUri(meta.uri),
		path = meta.path,
		name = best.name,
		kind_name = best.kind_name,
		line = best.line,
		character = best.character or 0,
	}
end

local async function references(options)
	if type(options) ~= "table" then options = {} end
	local context = resolve(options)
	local includeDeclaration = options.include_declaration == true

	local target, targetError
	if type(options.path) == "string" and options.path ~= "" then
		target, targetError = await positionOf(options.path, options.line, options)
	elseif type(options.symbol) == "string" and options.symbol ~= "" then
		target, targetError = await resolveSymbol(options.symbol, options)
	end
	if not target then
		return nil, targetError or "either `symbol`, or `path` with `line`, is required"
	end

	local handle, handleError = await ensure(options)
	if not handle then return nil, handleError end

	local ok, result = pcall(function()
		local targetUri = target.uri
		if target.full_path then targetUri = toUri(target.full_path) end
		return await handle.invoke("textDocument/references", {
			textDocument = { uri = targetUri },
			position = { line = target.line or 0, character = target.character or 0 },
			context = { includeDeclaration = includeDeclaration },
		})
	end)
	if not ok then return nil, tostring(result) .. stderrTail(handle, 800) end

	-- One read per file: the source line is what makes a reference list readable at a glance.
	local fileLines = {}
	local locations = {}
	for i = 1, #(result or {}) do
		local location = result[i]
		local fullPath = fromUri(location.uri)
		local range = location.range or {}
		local startPosition = range.start or {}
		local endPosition = range["end"] or {}
		if fileLines[fullPath] == nil then
			local okRead, lines = pcall(fs.read_lines, fullPath)
			fileLines[fullPath] = okRead and lines or false
		end
		local text = nil
		if fileLines[fullPath] then
			text = fileLines[fullPath][(startPosition.line or 0) + 1]
			if text then
				text = text:gsub("^%s+", ""):gsub("%s+$", "")
				if #text > 200 then text = text:sub(1, 200) .. "..." end
			end
		end
		locations[i] = {
			path = relative(fullPath, context),
			full_path = fullPath,
			uri = location.uri,
			line = startPosition.line,
			character = startPosition.character,
			end_line = endPosition.line,
			text = text,
			is_declaration = target.full_path == fullPath and target.line == startPosition.line,
		}
	end
	table.sort(locations, function(left, right)
		if left.path == right.path then return (left.line or 0) < (right.line or 0) end
		return left.path < right.path
	end)

	return locations, {
		symbol = target.name,
		kind_name = target.kind_name,
		path = target.path,
		line = target.line,
		include_declaration = includeDeclaration,
		count = #locations,
		root = context.root,
		server = context.name,
	}
end

-- `git status --porcelain` is the only cheap way to learn which files changed content-wise:
-- a repository answers in one process, without this the caller has to name its edits itself.
local async function gitChanges(context)
	if type(process) ~= "table" or type(process.exec) ~= "function" then return nil end
	if not fs.exists(context.root .. "/.git") then return nil end
	local invoker = process.exec("git",
		{ "-c", "core.quotepath=false", "status", "--porcelain", "--untracked-files=all" },
		{ cwd = context.root, timeout_seconds = 30 })
	if not invoker then return nil end
	local exitCode = await invoker:wait()
	if exitCode ~= 0 then return nil end

	local changes = {}
	local function add(path, kind)
		local normalized = slash(path)
		if normalized:lower():match("%.cs$") then
			changes[#changes + 1] = { path = normalized, type = kind }
		end
	end
	for _, line in ipairs(invoker:stdout("table")) do
		if #line > 3 then
			local indexStatus = line:sub(1, 1)
			local workStatus = line:sub(2, 2)
			local path = line:sub(4)
			if path:sub(1, 1) == "\"" and path:sub(-1) == "\"" then path = path:sub(2, -2) end
			local renameAt = path:find(" -> ", 1, true)
			if renameAt then
				add(path:sub(1, renameAt - 1), 3)
				path = path:sub(renameAt + 4)
			end
			if indexStatus == "D" or workStatus == "D" then
				add(path, 3)
			elseif indexStatus == "?" or indexStatus == "A" or indexStatus == "R" or indexStatus == "C" then
				add(path, 1)
			else
				add(path, 2)
			end
		end
	end
	return changes
end

local async function refresh(options)
	if type(options) ~= "table" then options = {} end
	local context = resolve(options)
	local handle, handleError = await ensure(options)
	if not handle then return nil, handleError end

	local current = fileSet(context)
	local known = store.session.get(context.key .. ":files") or {}
	local changes = {}
	local report = { created = 0, changed = 0, deleted = 0, source = "glob", total = 0 }

	local explicit = options.paths
	if type(explicit) == "string" then explicit = { explicit } end
	if type(explicit) == "table" and #explicit > 0 then
		report.source = "paths"
		for _, raw in ipairs(explicit) do
			local path = tostring(raw)
			if isAbsolute(path) then path = relative(path, context) end
			path = slash(path)
			if current[path] or fs.exists(context.root .. "/" .. path) then
				if known[path] then
					changes[#changes + 1] = { path = path, type = 2 }
					report.changed = report.changed + 1
				else
					changes[#changes + 1] = { path = path, type = 1 }
					report.created = report.created + 1
				end
				current[path] = true
			else
				if known[path] then
					changes[#changes + 1] = { path = path, type = 3 }
					report.deleted = report.deleted + 1
				end
				current[path] = nil
			end
		end
	else
		local byPath = {}
		local function add(path, kind)
			if not byPath[path] then byPath[path] = kind end
		end

		local fromGit = nil
		if options.use_git ~= false then fromGit = await gitChanges(context) end
		if fromGit then
			report.source = "git"
			for _, change in ipairs(fromGit) do
				local kind = change.type
				-- git reports an untracked file until it is committed, so a file the server already
				-- knows is a content update rather than a creation.
				if kind == 1 and known[change.path] then kind = 2 end
				add(change.path, kind)
			end
		end
		-- git says nothing about a file that was never tracked and is now gone, while the snapshot
		-- remembers it, so the set diff always runs and closes that gap in both directions.
		for path in pairs(current) do
			if not known[path] then add(path, 1) end
		end
		for path in pairs(known) do
			if not current[path] then add(path, 3) end
		end
		for path, kind in pairs(byPath) do
			changes[#changes + 1] = { path = path, type = kind }
			if kind == 1 then
				report.created = report.created + 1
			elseif kind == 2 then
				report.changed = report.changed + 1
			else
				report.deleted = report.deleted + 1
			end
		end
	end

	if #changes > 0 then
		local wire = {}
		for i, change in ipairs(changes) do
			wire[i] = { uri = toUri(context.root .. "/" .. change.path), type = change.type }
		end
		await handle.notify("workspace/didChangeWatchedFiles", { changes = wire })
	end
	store.session.set(context.key .. ":files", current)
	report.total = #changes
	report.server = context.name
	report.root = context.root
	return report, nil
end

_NS.ensure = ensure
_NS.ready = ready
_NS.workspace_symbols = workspaceSymbols
_NS.document_symbols = documentSymbols
_NS.flatten = flatten
_NS.cached = cached
_NS.close = close
_NS.restart = restart
_NS.diagnostics = diagnostics
_NS.log = log
_NS.resolve_symbol = resolveSymbol
_NS.position_of = positionOf
_NS.references = references
_NS.refresh = refresh
