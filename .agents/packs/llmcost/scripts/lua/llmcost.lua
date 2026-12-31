--[[
name: llmcost
title: LLM cost tracker
description: Prices the token usage of the current chat and its agentic tasks and shows the running total, split by token type, in a floating overlay.
namespace: llmcost
manuals: |
  --- llmcost - token spend of the current chat

  Every assistant message and every agentic task launch of this chat is recorded into the
  chat's ledger, priced per model and rendered into an overlay window over the message area.
  The ledger lives in store.chat, so it follows the chat and survives a restart. The window is
  re-appended under one replacement key on every load, so a reload replaces it - keeping its
  place, size and collapsed state - instead of opening a second one.

  Only tokens are stored: the price is computed at render time from the model's rate table and
  the record's own timestamp, so the overlay can break the total down by token type (cache hit,
  cache miss, output) and an updated price table re-prices the whole history.

  FUNCTIONS:

  --- llmcost.render()
    Ensures the overlay exists and refreshes it from the ledger.

  --- llmcost.record_message(payload)
    Records one message.assistant.stop payload. No-op without usage.

  --- llmcost.record_task(payload)
    Records one task.stop payload. Uses new_usage, never the cumulative usage, so a
    continuation is billed once.

  --- llmcost.stats([from]) -> table
    The aggregation behind the overlay: breakdown (per token type), models (per model),
    total, hit, miss, out, messages, tasks, unpriced. `from` is an optional unix timestamp;
    entries older than it are left out, which is how the llm-cost tool reports a window.

  --- llmcost.fill(view_model)
    Writes the aggregation into an existing dynamic view model.

  --- llmcost.balance() -> info, error
    The cached account balance and the last failure, if any. Never performs a request.
    info carries `available`, `entries` (currency, total, granted, topped_up) and `at`.

  --- async llmcost.refresh_balance() -> info, error
    Fetches the balance, refreshes the overlay and returns it. Awaited by the llm-cost tool.

  BALANCE:
    The account balance comes from the provider's /user/balance endpoint, authenticated with
    the DEEPSEEK_API_KEY environment variable. It is account-wide, so it lives in the shared
    app-session store rather than the chat ledger, and the script refreshes it in the
    background when it loads. A missing key or a failed request leaves the line out of the
    overlay and is reported by the tool instead of breaking anything.

  PRICES:
    Fixed from https://api-docs.deepseek.com/quick_start/pricing (2026-11-18), USD per 1M
    tokens. Off-peak is half of the peak rate; peak is 01:00-04:00 and 06:00-10:00 UTC,
    Monday to Friday, excluding Chinese public holidays. Weekends and the rest days of a
    Chinese public holiday are off-peak in full, make-up working days included: the
    provider defines peak as Monday to Friday, not as China's workday calendar. The 2027
    holiday schedule is built in, and dates outside it fall back to the plain weekday rule.
]]

-- Prices per 1M tokens, USD. Peak and off-peak differ by exactly a factor of two.
local prices = {
	["deepseek-flash"] = {
		hit = { off = 0.003, peak = 0.006 },
		miss = { off = 0.15, peak = 0.30 },
		out = { off = 0.60, peak = 1.20 },
	},
	["deepseek-v4-pro"] = {
		hit = { off = 0.022, peak = 0.044 },
		miss = { off = 0.66, peak = 1.32 },
		out = { off = 1.98, peak = 3.96 },
	},
}

-- The pricing page keeps billing these retired names under the Flash rate.
local aliases = {
	["deepseek-v4-flash"] = "deepseek-flash",
	["deepseek-v4-flash-vision-exp"] = "deepseek-flash",
}

-- Window geometry as fractions of the messages area, so it keeps its place on resize.
local geometry = { left = 0.68, top = 0.04, width = 0.31, height = 0.46 }

local xaml = [==[
<StackPanel xmlns="https://github.com/avaloniaui" Spacing="8" Margin="12">
	<StackPanel Spacing="2">
		<TextBlock Text="{Binding total}" FontSize="20" FontWeight="Bold"/>
		<TextBlock Text="{Binding calls}" FontSize="11" Opacity="0.65"/>
		<TextBlock Text="{Binding balance}" FontSize="11" Opacity="0.65" TextWrapping="Wrap"
			IsVisible="{Binding has_balance}"/>
	</StackPanel>
	<Border Height="1" Background="#33808080"/>
	<TextBlock Text="by token type" FontSize="10" Opacity="0.5"/>
	<ItemsControl ItemsSource="{Binding breakdown}">
		<ItemsControl.ItemTemplate>
			<DataTemplate>
				<Grid ColumnDefinitions="*,Auto,Auto,Auto" Margin="0,2">
					<TextBlock Grid.Column="0" Text="{Binding name}" FontSize="12"
						VerticalAlignment="Center"/>
					<TextBlock Grid.Column="1" Text="{Binding detail}" FontSize="11" Opacity="0.6"
						Margin="0,0,10,0" VerticalAlignment="Center"/>
					<TextBlock Grid.Column="2" Text="{Binding share}" FontSize="11" Opacity="0.8"
						Margin="0,0,10,0" VerticalAlignment="Center"/>
					<TextBlock Grid.Column="3" Text="{Binding cost}" FontSize="12"
						VerticalAlignment="Center"/>
				</Grid>
			</DataTemplate>
		</ItemsControl.ItemTemplate>
	</ItemsControl>
	<Border Height="1" Background="#33808080"/>
	<TextBlock Text="by model" FontSize="10" Opacity="0.5"/>
	<ItemsControl ItemsSource="{Binding models}">
		<ItemsControl.ItemTemplate>
			<DataTemplate>
				<Grid ColumnDefinitions="*,Auto" Margin="0,2">
					<StackPanel Grid.Column="0" Spacing="0">
						<TextBlock Text="{Binding name}" FontSize="12"/>
						<TextBlock Text="{Binding detail}" FontSize="10" Opacity="0.6"
							TextWrapping="Wrap"/>
					</StackPanel>
					<TextBlock Grid.Column="1" Text="{Binding cost}" FontSize="12"
						Margin="8,0,0,0" VerticalAlignment="Center"/>
				</Grid>
			</DataTemplate>
		</ItemsControl.ItemTemplate>
	</ItemsControl>
	<TextBlock Text="{Binding note}" FontSize="10" Opacity="0.6" TextWrapping="Wrap"
		IsVisible="{Binding has_note}"/>
</StackPanel>
]==]

local ledger = store.chat
local rowsKey = "rows"
local seenKey = "seen"

-- Chinese public holidays: the provider bills a whole holiday rest day at the off-peak rate.
-- The dates are China's, but both peak windows (01:00-04:00 and 06:00-10:00 UTC) fall inside
-- the same calendar day in China (09:00-12:00 and 14:00-18:00 CST), so the UTC date is the
-- one to compare against the schedule. Make-up working days are not modelled: the provider
-- defines peak as Monday to Friday, so a Saturday or Sunday stays off-peak either way.
-- The official 2027 State Council schedule; a year not listed falls back to the weekday rule.
local holidayRanges = {
    { 20270101, 20270103 }, -- New Year's Day
    { 20270205, 20270213 }, -- Spring Festival
    { 20270403, 20270405 }, -- Qingming Festival
    { 20270501, 20270505 }, -- International Workers' Day
    { 20270609, 20270609 }, -- Dragon Boat Festival
    { 20270915, 20270915 }, -- Mid-Autumn Festival
    { 20271001, 20271007 }, -- National Day
}

-- Peak: 01:00-04:00 and 06:00-10:00 UTC on weekdays. datetime.from_timestamp is UTC, so the
-- result never depends on the machine's time zone.
local function isPeak(timestamp)
    local dt = datetime.from_timestamp(timestamp)
    if dt.day_of_week == 6 or dt.day_of_week == 7 then return false end
    local date = dt.year * 10000 + dt.month * 100 + dt.day
    for _, range in ipairs(holidayRanges) do
        if date >= range[1] and date <= range[2] then return false end
    end
    return (dt.hour >= 1 and dt.hour < 4) or (dt.hour >= 6 and dt.hour < 10)
end

-- Prices are keyed by the bare model name: the provider name is a user-defined label in dASS.
local function modelOf(fullName)
	if fullName == nil or fullName == "" then return "unknown" end
	local parsed = dass.model.parse(fullName)
	local name = parsed and parsed.model or fullName
	return aliases[name] or name
end

-- Cached tokens, when reported, ARE the input: hit + miss is the input total, so input_tokens
-- is never added on top of them. Without cache metadata the whole input counts as a miss.
-- A provider that reports no split at all (or reports it as zero) is billed as a miss, never
-- as a free request: an expired cache has to land somewhere, and the miss rate is where.
local function tokensOf(usage)
	local input = usage.input_tokens or 0
	local hit = usage.input_cache_hit_tokens
	local miss = usage.input_cache_miss_tokens
	if hit == nil and miss == nil then
		return 0, input, usage.output_tokens or 0
	end

	hit = hit or 0
	miss = miss or math.max(input - hit, 0)
	if miss == 0 and input > hit then
		miss = input - hit
	end

	-- Cache writes reported outside the miss bucket (Anthropic-style) are billed as misses.
	local create = usage.cache_create_tokens or 0
	if create > 0 and input > hit + miss then
		miss = miss + create
	end

	return hit, miss, usage.output_tokens or 0
end

-- The three components are priced separately, which is the whole point of the breakdown:
-- a cache hit is two orders of magnitude cheaper than a miss.
local function costsOf(row)
	local rates = prices[row.model]
	if rates == nil then return nil end
	local peak = isPeak(row.at)
	local function rate(kind)
		local pair = rates[kind]
		return peak and pair.peak or pair.off
	end
	return (row.hit or 0) * rate("hit") / 1000000,
		(row.miss or 0) * rate("miss") / 1000000,
		(row.out or 0) * rate("out") / 1000000
end

local function fmtTokens(value)
	value = value or 0
	if value >= 1000000 then return string.format("%.2fM", value / 1000000) end
	if value >= 1000 then return string.format("%.1fk", value / 1000) end
	return tostring(value)
end

local function fmtCost(value)
	if value <= 0 then return "$0" end
	if value >= 1 then return string.format("$%.2f", value) end
	if value >= 0.01 then return string.format("$%.4f", value) end
	return string.format("$%.6f", value)
end

-- A share of the priced total: unpriced entries contribute tokens but no money, so the
-- percentages always add up to 100% of what could actually be billed.
local function pct(part, whole)
	if whole <= 0 then return "n/a" end
	return string.format("%.1f%%", part / whole * 100)
end

-- The balance is account-wide, not chat-wide, so it is kept in the store shared by every open
-- chat and never in the chat ledger.
local balanceStore = store.appsession
local balanceKey = "llmcost.balance"
local balanceErrorKey = "llmcost.balance.error"

-- Two decimals always: a balance is money the user may compare with a top-up receipt.
local function fmtBalanceMoney(currency, value)
	local text = string.format("%.2f", value or 0)
	if currency == "CNY" then return "¥" .. text end
	if currency == "USD" then return "$" .. text end
	return text .. " " .. (currency ~= "" and currency or "?")
end

-- One line for every currency the provider reports, e.g. "$0.75 · ¥-0.01". Sorted, because
-- a table that travelled through the shared store does not keep the order the API sent.
local function fmtBalance(info)
	local entries = {}
	for _, entry in ipairs(info.entries or {}) do
		entries[#entries + 1] = entry
	end
	table.sort(entries, function(a, b)
		local aUsd, bUsd = a.currency == "USD", b.currency == "USD"
		if aUsd ~= bUsd then return aUsd end
		return (a.currency or "") < (b.currency or "")
	end)

	local parts = {}
	for _, entry in ipairs(entries) do
		parts[#parts + 1] = fmtBalanceMoney(entry.currency, entry.total)
	end
	return table.concat(parts, " · ")
end

-- One entry per message or task launch, deduplicated by id: a hook registered twice (a pack
-- file and a runtime registration) must not bill the same request twice.
local function record(id, model, usage, who, kind, status, at)
	local seen = ledger.get_or_add(seenKey, {})
	if seen[id] then return end
	seen[id] = true

	local hit, miss, out = tokensOf(usage)
	local rows = ledger.get_or_add(rowsKey, {})
	rows[#rows + 1] = {
		id = id,
		kind = kind,
		model = model,
		who = who,
		status = status,
		hit = hit,
		miss = miss,
		out = out,
		at = at,
	}
	ledger.save()
end

-- An optional lower bound (unix seconds) narrows the report to a window; the overlay always
-- calls it without one.
local function aggregate(from)
	local source = ledger.get_or_add(rowsKey, {})
	local rows = source
	if from ~= nil then
		rows = {}
		for _, row in ipairs(source) do
			if (row.at or 0) >= from then
				rows[#rows + 1] = row
			end
		end
	end
	local groups = {}
	local order = {}
	local total, unpriced = 0, 0
	local hitSum, missSum, outSum = 0, 0, 0
	local costHit, costMiss, costOut = 0, 0, 0
	local messages, tasks = 0, 0

	for _, row in ipairs(rows) do
		local key = row.model or "unknown"
		local group = groups[key]
		if group == nil then
			group = { name = key, cost = 0, priced = true, count = 0 }
			groups[key] = group
			order[#order + 1] = group
		end

		group.count = group.count + 1
		hitSum = hitSum + (row.hit or 0)
		missSum = missSum + (row.miss or 0)
		outSum = outSum + (row.out or 0)
		if row.kind == "task" then
			tasks = tasks + 1
		else
			messages = messages + 1
		end

		local hitCost, missCost, outCost = costsOf(row)
		if hitCost == nil then
			group.priced = false
			unpriced = unpriced + 1
		else
			group.cost = group.cost + hitCost + missCost + outCost
			total = total + hitCost + missCost + outCost
			costHit = costHit + hitCost
			costMiss = costMiss + missCost
			costOut = costOut + outCost
		end
	end

	table.sort(order, function(a, b) return a.cost > b.cost end)

	local breakdown = {
		{ name = "Cache hit", detail = fmtTokens(hitSum), share = pct(costHit, total), cost = fmtCost(costHit) },
		{ name = "Cache miss", detail = fmtTokens(missSum), share = pct(costMiss, total), cost = fmtCost(costMiss) },
		{ name = "Output", detail = fmtTokens(outSum), share = pct(costOut, total), cost = fmtCost(costOut) },
	}

	local models = {}
	for _, group in ipairs(order) do
		models[#models + 1] = {
			name = group.name,
			detail = string.format("%d calls", group.count),
			cost = group.priced and fmtCost(group.cost) or "no price",
		}
	end

	return {
		breakdown = breakdown,
		models = models,
		total = total,
		hit = hitSum,
		miss = missSum,
		out = outSum,
		messages = messages,
		tasks = tasks,
		unpriced = unpriced,
	}
end

-- A revived command has no upvalues but resolves globals, so it reaches the current namespace.
local function put(vm, name, value)
	if vm.set ~= nil then
		vm:set(name, value)
	else
		vm[name] = value
	end
end

local function fill(vm)
	local stats = aggregate()
	put(vm, "total", fmtCost(stats.total))
	put(vm, "calls", string.format("%d messages · %d task launches", stats.messages, stats.tasks))
	local balance = balanceStore.get(balanceKey)
	if balance ~= nil then
		put(vm, "has_balance", true)
		put(vm, "balance", "balance " .. fmtBalance(balance))
	else
		local balanceError = balanceStore.get(balanceErrorKey)
		put(vm, "has_balance", balanceError ~= nil)
		put(vm, "balance", balanceError ~= nil and ("balance n/a - " .. balanceError) or "")
	end
	put(vm, "breakdown", stats.breakdown)
	put(vm, "models", stats.models)
	put(vm, "has_note", stats.unpriced > 0)
	if stats.unpriced > 0 then
		put(vm, "note", string.format("%d entries without a price: the model is not in the price table", stats.unpriced))
	else
		put(vm, "note", "")
	end
end

local function newVm()
	local vm = {
		total = "$0",
		calls = "",
		balance = "",
		has_balance = false,
		breakdown = {},
		models = {},
		note = "",
		has_note = false,
	}
	return vm
end

-- The window is one chat additional-data item under a fixed replacement key: re-appending on
-- every load replaces it (the place, the size and the collapsed state are inherited from the
-- previous item) instead of opening a second window. No handle has to be kept anywhere.
local liveVm = nil
local overlayHandle = nil

local function createOverlay()
	local vm = newVm()
	local control = dass.ui.create_control(xaml, vm)
	local options = {
		surface = "overlay",
		title = "Chat spend",
		replacement_key = "llmcost",
		closeable = false,
	}

	-- A window already in the chat keeps its place: seeding the geometry again would move it back.
	if not dass.chat.has_data("llmcost") then
		options.left = geometry.left
		options.top = geometry.top
		options.width = geometry.width
		options.height = geometry.height
	end

	dass.chat.append_data(control, options)
	liveVm = vm   -- only after a successful append: a failed load retries on the next event
	overlayHandle = control
	fill(vm)
end

-- A missing key is a fact to report, not an exception: the tool shows it and the overlay drops
-- the line, so a machine without DeepSeek credentials still renders the cost table.
local async function fetchBalance()
	local key = os.env("DEEPSEEK_API_KEY")
	if key == nil or key == "" then
		return nil, "DEEPSEEK_API_KEY is not set"
	end

	local response = await web.request("GET", "https://api.deepseek.com/user/balance", {
		headers = { ["Authorization"] = "Bearer " .. key, ["Accept"] = "application/json" },
		timeout = 15,
	})
	if response == nil then
		return nil, "no response from the balance endpoint"
	end
	if response.status_code ~= 200 then
		return nil, string.format("the balance endpoint answered HTTP %s", tostring(response.status_code))
	end

	local parsed, data = pcall(json.decode, response.content or "")
	if not parsed or type(data) ~= "table" then
		return nil, "the balance endpoint returned no JSON"
	end

	local entries = {}
	for _, item in ipairs(data.balance_infos or {}) do
		entries[#entries + 1] = {
			currency = item.currency or "",
			total = tonumber(item.total_balance) or 0,
			granted = tonumber(item.granted_balance) or 0,
			topped_up = tonumber(item.topped_up_balance) or 0,
		}
	end
	if #entries == 0 then
		return nil, "the balance endpoint returned no balances"
	end

	return { available = data.is_available == true, entries = entries, at = time.now() }, nil
end

-- The cached value and the last failure, for callers that must not block on the network.
llmcost.balance = function()
	return balanceStore.get(balanceKey), balanceStore.get(balanceErrorKey)
end

-- A failed overlay refresh must not fail the tool that asked for the balance.
local async function refreshBalance()
	local info, balanceError = await fetchBalance()
	if info == nil then
		balanceStore.set(balanceErrorKey, balanceError)
	else
		balanceStore.set(balanceErrorKey, nil)
		balanceStore.set(balanceKey, info)
	end

	local rendered, renderError = pcall(llmcost.render)
	if not rendered then
		dass.log.warning("llmcost: the overlay could not be refreshed: {Error}", tostring(renderError))
	end
	return info, balanceError
end

llmcost.refresh_balance = refreshBalance
llmcost.format_balance = fmtBalance

-- A spent message is the natural moment to re-price the account: the endpoint is account-wide and
-- rate-limited, so it is polled on a period instead of on every render.
local balanceRefreshPeriod = 300
local balanceRefreshStartedAt = 0

local function maybeRefreshBalance()
	local info = balanceStore.get(balanceKey)
	local now = time.now()
	if now - ((info ~= nil and info.at) or 0) < balanceRefreshPeriod then return end
	if balanceRefreshStartedAt ~= 0 and now - balanceRefreshStartedAt < 60 then return end
	balanceRefreshStartedAt = now
	task.run(async function()
		await task.without_cancellation(refreshBalance)
	end)
end

llmcost.fill = fill
llmcost.stats = aggregate

llmcost.render = function()
	if liveVm == nil then
		createOverlay()
	else
		fill(liveVm)
	end
	maybeRefreshBalance()
end

llmcost.record_message = function(payload)
	if payload == nil or payload.usage == nil then return end
	local at = time.now()
	local id = payload.message_id
	if id == nil then
		id = string.format("%s:%s:%s", tostring(payload.index), tostring(payload.cycle), tostring(at))
	end
	record("m:" .. tostring(id), modelOf(payload.usage.model), payload.usage,
		payload.agent or "agent", "message", payload.status, at)
	llmcost.render()
end

llmcost.record_task = function(payload)
	if payload == nil or payload.new_usage == nil then return end
	local at = time.now()
	record("t:" .. tostring(payload.task_id) .. ":" .. tostring(payload.started_at),
		modelOf(payload.model), payload.new_usage,
		payload.task_name or payload.source_id or "task", "task", payload.status, at)
	llmcost.render()
end

-- The overlay is created when the script loads; a chat without a Lua state yet gets it on the
-- first hook or the first tool call. A failed append must not kill the whole namespace.
local ok, err = pcall(llmcost.render)
if not ok then
	dass.log.warning("llmcost: the overlay could not be created at load: {Error}", tostring(err))
end

-- An update re-appends under the same replacement key, which replaces the window in place and keeps its
-- position, size and collapsed state - so the update slot is empty. A disable has to take the window down:
-- the chunk is gone, and nothing is left to refresh it.
local function removeOverlay()
	liveVm = nil
	local handle = overlayHandle
	overlayHandle = nil
	if handle == nil then return end

	local removed, removeError = pcall(dass.chat.remove_data, handle)
	if not removed then
		dass.log.warning("llmcost: the overlay could not be removed: {Error}", tostring(removeError))
	end
end

return nil, removeOverlay
