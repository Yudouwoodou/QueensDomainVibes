-- Writes game events to the event file that the companion program follows, and to UE4SS.log.
-- Nothing here raises an error: a failure is logged once and the game carries on.

local Events = {}

local FORMAT_VERSION = 1
local LOG_PREFIX = "[QueensDomainVibes] "

local file = nil
local sequence = 0
local log_events = true
local file_error_logged = false

function Events.log(message)
    print(LOG_PREFIX .. tostring(message) .. "\n")
end

local function report_file_error(message)
    if not file_error_logged then
        file_error_logged = true
        Events.log("ERROR: event file problem, events may be missing: " .. tostring(message))
    end
end

-- Keeps a value from breaking the tab-separated line format.
local function clean(value)
    return (tostring(value):gsub("[\t\r\n]", " "))
end

-- Fixed-point text that always uses a dot, whatever the process locale is.
function Events.number(value, decimals)
    return (string.format("%." .. decimals .. "f", value):gsub(",", "."))
end

-- Empties the event file and keeps it open.
function Events.open(path, enable_log)
    log_events = enable_log
    if not path then
        report_file_error("the TEMP environment variable is not set")
        return
    end
    local ok, handle, message = pcall(io.open, path, "wb")
    if ok and handle then
        file = handle
        Events.log("Writing events to " .. path)
    else
        report_file_error(ok and message or handle)
    end
end

-- Writes one event. `fields` is an array of the values after the event type.
-- `log_text` replaces the fields in the log; pass false to leave the event out of the log.
function Events.write(event_type, fields, log_text)
    sequence = sequence + 1

    local parts = { tostring(FORMAT_VERSION), tostring(sequence), event_type }
    for _, value in ipairs(fields) do
        parts[#parts + 1] = clean(value)
    end

    if file then
        local ok, result, message = pcall(file.write, file, table.concat(parts, "\t") .. "\n")
        if ok and result then
            ok, result, message = pcall(file.flush, file)
        end
        if not (ok and result) then
            report_file_error(ok and message or result)
        end
    end

    if log_events and log_text ~= false then
        Events.log(string.format("#%d %s %s", sequence, event_type, log_text or table.concat(parts, " ", 4)))
    end
end

return Events
