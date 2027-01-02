--[[
name: youtube-transcripts
display-name:
  iv: YouTube transcripts
  ru-RU: Транскрипты YouTube
display-description:
  iv: Fetches a YouTube video's transcript - its manual or auto-generated captions - from a link or an 11-character video ID, with no API key. `action` = `info` returns the video details and the caption languages; `lang` chooses the language, `timestamps` adds [MM:SS] marks.
  ru-RU: Достаёт транскрипт видео YouTube - ручные или авто-субтитры - по ссылке или 11-символьному ID, без API-ключа. `action` = `info` отдаёт метаданные и список языковых дорожек; `lang` выбирает язык, `timestamps` добавляет метки [MM:SS].
description: Fetches a YouTube video's transcript - its manual or auto-generated captions - from a video URL or an 11-character video ID, with no API key. Use it when the user wants to read, summarize, quote or search what is said in a YouTube video, or asks which caption languages the video has. Pass `action` = `info` to get the video details and the available caption languages without fetching the text; `lang` picks the caption language, `timestamps` keeps the [MM:SS] marks and `start_time`/`end_time` read a slice of a long video.
category:
  iv: Web
  ru-RU: Веб
icon: Subtitles
behaviours:
  - internet-access
argument-schema: >-
  {
    "type": "object",
    "properties": {
      "url": {
        "type": "string",
        "description": "YouTube video URL (watch, youtu.be, shorts, embed, live) or the 11-character video ID.",
        "main": true
      },
      "action": {
        "type": "string",
        "enum": ["transcript", "info"],
        "description": "'transcript' (default) returns the caption text; 'info' returns the title, author, duration and the available caption languages."
      },
      "lang": {
        "type": "string",
        "description": "Caption language code such as 'en' or 'ru'. Omit to take English or the first available track. A language the video does not have is an error that lists the available ones."
      },
      "timestamps": {
        "type": "boolean",
        "description": "One line per caption segment prefixed with [MM:SS]. Default false: the segments are joined into flowing prose."
      },
      "start_time": {
        "type": "number",
        "description": "Skip the segments that start before this many seconds."
      },
      "end_time": {
        "type": "number",
        "description": "Skip the segments that start at or after this many seconds."
      },
      "max_chars": {
        "type": "integer",
        "description": "Cut the transcript text to at most this many characters. Default 60000; 0 means no limit."
      }
    },
    "required": ["url"],
    "additionalProperties": false
  }
]]

local args = tool_args or {}
local res = dass.tool.current_call()
res.use_markdown = true
res.status_icon = "Subtitles"; res.status_title = "Reading YouTube..."

local androidUserAgent = "com.google.android.youtube/20.10.38 (Linux; U; Android 14) gzip"
local browserUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36"
local defaultMaxChars = 60000

local function fail(message)
	res.status_icon = "AlertCircle"; res.status_title = "YouTube transcripts failed"
	res:write("**Error:** " .. message)
	res:complete(false)
end

local function trim(text)
	return (text:match("^%s*(.-)%s*$"))
end

local function video_id_from(input)
	local text = trim(input)
	if text == "" then return nil end
	-- The query form, then the path forms, then a bare ID.
	local id = text:match("[?&]v=([%w_%-]+)")
		or text:match("youtu%.be/([%w_%-]+)")
		or text:match("/shorts/([%w_%-]+)")
		or text:match("/embed/([%w_%-]+)")
		or text:match("/live/([%w_%-]+)")
		or text:match("/v/([%w_%-]+)")
	if id then return id end
	if text:match("^[%w_%-]+$") then return text end
	return nil
end

local function decode_entities(text)
	local function from_code(code)
		if utf8 and utf8.char then return utf8.char(code) end
		return string.char(code % 256)
	end
	text = (text:gsub("&#[xX](%x+);", function(hex) return from_code(tonumber(hex, 16) or 63) end))
	text = (text:gsub("&#(%d+);", function(dec) return from_code(tonumber(dec) or 63) end))
	text = (text:gsub("&lt;", "<"))
	text = (text:gsub("&gt;", ">"))
	text = (text:gsub("&quot;", '"'))
	text = (text:gsub("&apos;", "'"))
	text = (text:gsub("&nbsp;", " "))
	text = (text:gsub("&amp;", "&"))
	return text
end

local function format_time(seconds)
	seconds = math.max(0, math.floor(tonumber(seconds) or 0))
	local hours = math.floor(seconds / 3600)
	local minutes = math.floor((seconds % 3600) / 60)
	local rest = seconds % 60
	if hours > 0 then return string.format("%d:%02d:%02d", hours, minutes, rest) end
	return string.format("%d:%02d", minutes, rest)
end

local function track_name(track)
	local name = track.name
	if type(name) == "table" then
		if type(name.simpleText) == "string" then return name.simpleText end
		if type(name.runs) == "table" and type(name.runs[1]) == "table" and type(name.runs[1].text) == "string" then
			return name.runs[1].text
		end
	end
	return type(track.languageCode) == "string" and track.languageCode or "?"
end

local function track_kind(track)
	if track.kind == "asr" then return "auto-generated" end
	return "manual"
end

-- Manual tracks win over auto-generated ones, and 'en' wins over the first of whatever is there.
local function find_track(tracks, wanted)
	local code = wanted:lower():gsub("_", "-")
	local base = code:match("^([%a]+)") or code
	local function matches(track_code)
		local lowered = track_code:lower()
		return lowered == code or lowered == base or lowered:sub(1, #base + 1) == base .. "-"
	end
	for _, manual in ipairs({ true, false }) do
		for _, track in ipairs(tracks) do
			if type(track.languageCode) == "string" and matches(track.languageCode) then
				if not manual or track.kind ~= "asr" then return track end
			end
		end
	end
	return nil
end

local function default_track(tracks)
	local english = find_track(tracks, "en")
	if english then return english end
	for _, track in ipairs(tracks) do
		if track.kind ~= "asr" then return track end
	end
	return tracks[1]
end

-- The caption URL comes signed with fmt=srv3 already, and a second fmt parameter is ignored, so replace it.
local function timedtext_url(base_url)
	if base_url:find("[?&]fmt=") then
		return (base_url:gsub("([?&])fmt=[^&]*", "%1fmt=json3", 1))
	end
	if base_url:find("?") then return base_url .. "&fmt=json3" end
	return base_url .. "?fmt=json3"
end

local function parse_json3(body)
	local ok, data = pcall(json.decode, body)
	if not ok or type(data) ~= "table" or type(data.events) ~= "table" then return nil end
	local segments = {}
	for _, event in ipairs(data.events) do
		if type(event) == "table" and type(event.segs) == "table" then
			local parts = {}
			for _, seg in ipairs(event.segs) do
				if type(seg) == "table" and type(seg.utf8) == "string" then parts[#parts + 1] = seg.utf8 end
			end
			-- Auto-generated tracks emit bare newline events that carry no text.
			local text = trim((table.concat(parts):gsub("%s+", " ")))
			if text ~= "" then
				segments[#segments + 1] = {
					start = (tonumber(event.tStartMs) or 0) / 1000,
					duration = (tonumber(event.dDurationMs) or 0) / 1000,
					text = text,
				}
			end
		end
	end
	return segments
end

local function parse_srv3(body)
	local segments = {}
	for attributes, inner in body:gmatch("<p%s+([^>]*)>(.-)</p>") do
		local text = decode_entities((inner:gsub("<[^>]->", "")))
		text = trim((text:gsub("%s+", " ")))
		if text ~= "" then
			segments[#segments + 1] = {
				start = (tonumber(attributes:match('t="(%d+)"')) or 0) / 1000,
				duration = (tonumber(attributes:match('d="(%d+)"')) or 0) / 1000,
				text = text,
			}
		end
	end
	if #segments == 0 then return nil end
	return segments
end

-- The ANDROID client returns captions without a poToken; ANDROID_VR is the spare for when it does not.
local async function fetch_player(video_id)
	local attempts = {
		{
			name = "ANDROID", version = "20.10.38", user_agent = androidUserAgent,
			extra = { androidSdkVersion = 30 }
		},
		{
			name = "ANDROID_VR", version = "1.60.19",
			user_agent = "com.google.android.apps.youtube.vr.oculus/1.60.19 (Linux; U; Android 12; en_US; Quest 3 Build/SQ3A.220605.009.A1) gzip",
			extra = { deviceMake = "Oculus", deviceModel = "Quest 3", androidSdkVersion = 32, osName = "Android", osVersion = "12" }
		},
	}
	local last_error
	for _, attempt in ipairs(attempts) do
		local client = { hl = "en", gl = "US", clientName = attempt.name, clientVersion = attempt.version }
		for key, value in pairs(attempt.extra) do client[key] = value end
		local response = await web.request("POST", "https://www.youtube.com/youtubei/v1/player?prettyPrint=false", {
			content = { context = { client = client }, videoId = video_id },
			content_type = "application/json",
			headers = { ["User-Agent"] = attempt.user_agent, ["Accept-Language"] = "en" },
			timeout = 30
		})
		if response.status_code == 429 then
			return nil, string.format("YouTube rate-limited the request (HTTP 429) for video %s - wait a bit and try again", video_id)
		end
		if response.status_code == 200 then
			local ok, data = pcall(json.decode, response.content)
			if ok and type(data) == "table" then
				local status = data.playabilityStatus
				if type(status) == "table" and status.status ~= "OK" then
					last_error = string.format("YouTube answered %s for video %s: %s", tostring(status.status), video_id, tostring(status.reason or "no reason given"))
				else
					return data
				end
			else
				last_error = string.format("YouTube sent a reply that is not JSON for video %s", video_id)
			end
		else
			last_error = string.format("YouTube answered HTTP %d for video %s", response.status_code, video_id)
		end
	end
	return nil, last_error
end

local async function fetch_segments(base_url)
	local response = await web.request("GET", timedtext_url(base_url), {
		headers = { ["User-Agent"] = browserUserAgent, ["Accept-Language"] = "en" },
		timeout = 30
	})
	if response.status_code ~= 200 then
		return nil, string.format("the caption endpoint answered HTTP %d", response.status_code)
	end
	if type(response.content) ~= "string" or trim(response.content) == "" then
		return nil, "the caption endpoint returned an empty body"
	end
	local segments = parse_json3(response.content) or parse_srv3(response.content)
	if not segments or #segments == 0 then
		return nil, "the caption body held no readable segments"
	end
	return segments
end

-- A missing argument arrives as a null value (not nil), so every field is checked by type.
if type(args.url) ~= "string" or trim(args.url) == "" then
	fail("the 'url' argument is required - pass a YouTube video URL or its 11-character ID.")
	return
end

local video_id = video_id_from(args.url)
if not video_id then
	fail(string.format("'%s' is not a YouTube video URL or an 11-character video ID.", trim(args.url)))
	return
end

local action = "transcript"
if type(args.action) == "string" and trim(args.action) ~= "" then action = trim(args.action):lower() end
if action ~= "transcript" and action ~= "info" then
	fail(string.format("unknown action '%s' - use 'transcript' or 'info'.", action))
	return
end

res.status_title = "Fetching video " .. video_id
local data, player_error = await fetch_player(video_id)
if not data then
	fail(tostring(player_error or "YouTube did not answer"))
	return
end

local details = type(data.videoDetails) == "table" and data.videoDetails or {}
local title = type(details.title) == "string" and details.title or video_id
local author = type(details.author) == "string" and details.author or "unknown"
local duration = tonumber(details.lengthSeconds) or 0
local tracks = data.captions and data.captions.playerCaptionsTracklistRenderer and data.captions.playerCaptionsTracklistRenderer.captionTracks
if type(tracks) ~= "table" or #tracks == 0 then tracks = nil end

local languages = {}
for _, track in ipairs(tracks or {}) do
	languages[#languages + 1] = {
		code = tostring(track.languageCode or "?"),
		name = track_name(track),
		auto_generated = track.kind == "asr",
	}
end

if action == "info" then
	local report = {
		"# " .. title,
		"",
		string.format("- **Video:** https://www.youtube.com/watch?v=%s", video_id),
		string.format("- **Author:** %s", author),
		string.format("- **Duration:** %s", format_time(duration)),
	}
	if tracks then
		report[#report + 1] = ""
		report[#report + 1] = "## Caption languages"
		report[#report + 1] = ""
		report[#report + 1] = "| Code | Language | Type |"
		report[#report + 1] = "| --- | --- | --- |"
		for _, track in ipairs(tracks) do
			report[#report + 1] = string.format("| %s | %s | %s |", tostring(track.languageCode or "?"), track_name(track), track_kind(track))
		end
		local picked = default_track(tracks)
		report[#report + 1] = ""
		report[#report + 1] = string.format("Without `lang` the tool reads %s (%s).", track_name(picked), tostring(picked.languageCode))
	else
		report[#report + 1] = ""
		report[#report + 1] = "The video has no captions - neither manual nor auto-generated."
	end
	report[#report + 1] = ""
	res:write(table.concat(report, "\n"))
	res.structured = {
		video_id = video_id,
		title = title,
		author = author,
		duration_seconds = duration,
		languages = languages,
	}
	res.status_icon = "Check"; res.status_title = "Video info"
	res:complete(true)
	return
end

if not tracks then
	fail(string.format("video %s has no captions - neither manual nor auto-generated.", video_id))
	return
end

local track
if type(args.lang) == "string" and trim(args.lang) ~= "" then
	track = find_track(tracks, trim(args.lang))
	if not track then
		local listed = {}
		for _, candidate in ipairs(tracks) do
			listed[#listed + 1] = string.format("%s (%s, %s)", tostring(candidate.languageCode or "?"), track_name(candidate), track_kind(candidate))
		end
		fail(string.format("video %s has no '%s' captions. Available: %s.", video_id, trim(args.lang), table.concat(listed, "; ")))
		return
	end
else
	track = default_track(tracks)
end

if type(track.baseUrl) ~= "string" or track.baseUrl == "" then
	fail(string.format("the %s caption track of video %s carries no caption URL.", tostring(track.languageCode), video_id))
	return
end

res.status_title = "Downloading captions"
local segments, caption_error = await fetch_segments(track.baseUrl)
if not segments then
	fail(string.format("could not read the %s captions of video %s: %s", tostring(track.languageCode), video_id, tostring(caption_error)))
	return
end

local from = type(args.start_time) == "number" and args.start_time or nil
local to = type(args.end_time) == "number" and args.end_time or nil
local kept = {}
for _, segment in ipairs(segments) do
	if (from == nil or segment.start >= from) and (to == nil or segment.start < to) then
		kept[#kept + 1] = segment
	end
end
if #kept == 0 then
	fail(string.format("no caption segment of video %s starts between %s and %s seconds.", video_id, tostring(from or 0), tostring(to or "the end")))
	return
end

local timestamps = args.timestamps == true
local pieces = {}
if timestamps then
	for _, segment in ipairs(kept) do
		pieces[#pieces + 1] = string.format("[%s] %s", format_time(segment.start), segment.text)
	end
else
	for _, segment in ipairs(kept) do pieces[#pieces + 1] = segment.text end
end
local body = table.concat(pieces, timestamps and "\n" or " ")

local max_chars = defaultMaxChars
if type(args.max_chars) == "number" then
	max_chars = math.floor(args.max_chars)
	if max_chars < 0 then max_chars = 0 end
end
local total_chars = #body
local truncated = false
if max_chars > 0 and total_chars > max_chars then
	local cut = body:sub(1, max_chars)
	local last_space = cut:match("^.*()%s")
	if last_space and last_space > max_chars * 0.6 then cut = cut:sub(1, last_space - 1) end
	body = cut
	truncated = true
end

local report = {
	"# " .. title,
	"",
	string.format("- **Video:** https://www.youtube.com/watch?v=%s", video_id),
	string.format("- **Author:** %s", author),
	string.format("- **Duration:** %s", format_time(duration)),
	string.format("- **Captions:** %s (%s, %s), %d segments, %d characters", track_name(track), tostring(track.languageCode or "?"), track_kind(track), #kept, total_chars),
	"",
	"---",
	"",
	body,
}
if truncated then
	report[#report + 1] = ""
	report[#report + 1] = string.format("_Truncated to %d of %d characters - raise `max_chars` or use `start_time`/`end_time` to read the rest._", #body, total_chars)
end
report[#report + 1] = ""

res:write(table.concat(report, "\n"))
res.structured = {
	video_id = video_id,
	title = title,
	author = author,
	duration_seconds = duration,
	language = track.languageCode,
	language_name = track_name(track),
	auto_generated = track.kind == "asr",
	segments = #kept,
	characters = total_chars,
	truncated = truncated,
}
res.status_icon = "Check"; res.status_title = "Transcript ready"
res:complete(true)
