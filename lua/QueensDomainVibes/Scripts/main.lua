-- QueensDomainVibes: observes rumble requests and player events, and writes them to an event file.
-- It only reads from the game. What vibrates, and how strongly, is decided by the companion program.

local Events = require("events")
local Settings = require("settings")

local MOD_VERSION = "0.1.0"
local EVENT_FILE_NAME = "QueensDomainVibes-events.tsv"

local HOOK_RETRY_MS = 1000
local HOOK_WARNING_SECONDS = 60
local ALIVE_INTERVAL_MS = 250
-- At most five untracked looped requests per second for each effect.
local UNTRACKED_LOOP_INTERVAL_SECONDS = 0.2
-- Written when the distance cannot be read. Far enough that the companion's distance scaling gives 0.
local UNKNOWN_DISTANCE = 999999

local PLAYER_CLASS = "/Game/Player/FS_PlayerChar.FS_PlayerChar_C"

-- The local player, refreshed by the alive loop so that hooks do not have to search for it.
local player_controller = nil
local player_first_seen = nil

local tracked_loops = {}
local next_loop_id = 1
local untracked_loop_times = {}

local reported_errors = {}

-- Wraps a callback so that it never raises into the game. Each callback reports only its first error.
local function guarded(name, callback)
    return function(...)
        local ok, message = pcall(callback, ...)
        if not ok and not reported_errors[name] then
            reported_errors[name] = true
            Events.log("ERROR in " .. name .. " (reported once): " .. tostring(message))
        end
        -- Returns nothing: a returned value would replace the game function's own result.
    end
end

-- True when the object exists and the game has not marked it for destruction.
-- A destroyed component stays "valid" to UE4SS until garbage collection, hence the PendingKill check.
local function is_usable(object)
    if object == nil then
        return false
    end
    local ok, usable = pcall(function()
        return object:IsValid() and not object:HasAnyInternalFlags(EInternalObjectFlags.PendingKill)
    end)
    return ok and usable == true
end

-- Value of a hook parameter, or nil when it is missing or cannot be read.
local function read(param)
    if param == nil then
        return nil
    end
    local ok, value = pcall(function() return param:get() end)
    if ok then
        return value
    end
    return nil
end

local function flag(value)
    return value and "1" or "0"
end

---------------------------------------------------------------------------------------------------
-- Player
---------------------------------------------------------------------------------------------------

local function refresh_player_controller()
    player_controller = nil
    for _, controller in ipairs(FindAllOf("PlayerController") or {}) do
        if is_usable(controller) and controller:IsLocalPlayerController() then
            player_controller = controller
            return
        end
    end
end

local function get_player_pawn()
    if not is_usable(player_controller) then
        return nil
    end
    local ok, pawn = pcall(function() return player_controller.Pawn end)
    if ok and is_usable(pawn) then
        return pawn
    end
    return nil
end

local function is_game_paused()
    local statics = StaticFindObject("/Script/Engine.Default__GameplayStatics")
    if is_usable(statics) and is_usable(player_controller) then
        return statics:IsGamePaused(player_controller) == true
    end
    return false
end

---------------------------------------------------------------------------------------------------
-- Rumble
---------------------------------------------------------------------------------------------------

local function belongs_to(component, pawn)
    local ok, result = pcall(function()
        local owner = component:GetOwner()
        return is_usable(owner) and owner == pawn
    end)
    return ok and result
end

-- Distance from the pawn to the rumble, or nil when either position cannot be read.
local function distance_to(pawn, component, location_param)
    local ok, distance = pcall(function()
        -- For attached rumble the Location parameter is an offset, so use the component's position.
        local from = component and component:K2_GetComponentLocation() or read(location_param)
        local to = pawn:K2_GetActorLocation()
        local x, y, z = from.X - to.X, from.Y - to.Y, from.Z - to.Z
        return math.sqrt(x * x + y * y + z * z)
    end)
    -- The self-comparison rejects NaN.
    if ok and distance == distance then
        return distance
    end
    return nil
end

local function is_loop_playing(loop)
    local ok, playing = pcall(function()
        -- The name check catches an object slot that the engine has reused for something else.
        return is_usable(loop.component)
            and loop.component:GetFullName() == loop.full_name
            and loop.component:IsActive()
    end)
    return ok and playing == true
end

-- Returns the loop id for a looped component, reusing it if the component is already tracked.
local function track_loop(component)
    local full_name = component:GetFullName()
    for id, loop in pairs(tracked_loops) do
        if loop.full_name == full_name then
            loop.component = component
            return id
        end
    end
    local id = next_loop_id
    next_loop_id = next_loop_id + 1
    tracked_loops[id] = { component = component, full_name = full_name }
    return id
end

local function end_finished_loops()
    for id, loop in pairs(tracked_loops) do
        if not is_loop_playing(loop) then
            tracked_loops[id] = nil
            Events.write("loop_end", { id })
        end
    end
end

-- Limits repeated looped requests that have no component to track (keyboard and mouse).
local function untracked_loop_allowed(effect_name)
    local now = os.clock()
    local last = untracked_loop_times[effect_name]
    if last and now - last < UNTRACKED_LOOP_INTERVAL_SECONDS then
        return false
    end
    untracked_loop_times[effect_name] = now
    return true
end

local function on_rumble(_, effect_param, attached_param, attach_to_param, _, location_param, _,
                         looping_param, intensity_param, _, _, _, _, component_param)
    local effect = read(effect_param)
    if not is_usable(effect) then
        return -- No effect was requested, so the game plays nothing either.
    end
    local effect_name = effect:GetFName():ToString()
    local looping = read(looping_param) == true
    local intensity = read(intensity_param) or 1.0

    local component = read(component_param)
    local has_component = is_usable(component)

    local loop_id = 0
    if looping then
        if has_component then
            loop_id = track_loop(component)
        elseif not untracked_loop_allowed(effect_name) then
            return
        end
    end

    local attached = read(attached_param) == true
    local attach_to = attached and read(attach_to_param) or nil
    if not is_usable(attach_to) then
        attach_to = nil
    end

    local pawn = get_player_pawn()
    local source, distance = "world", nil
    if pawn and attach_to and belongs_to(attach_to, pawn) then
        source, distance = "player", 0
    elseif pawn and (attach_to or not attached) then
        distance = distance_to(pawn, attach_to, location_param)
    end

    local intensity_text = Events.number(intensity, 3)
    local distance_text = Events.number(distance or UNKNOWN_DISTANCE, 1)
    Events.write("rumble",
        { effect_name, intensity_text, flag(looping), source, distance_text, loop_id },
        string.format("effect=%s intensity=%s looping=%s source=%s distance=%s loop=%d component=%s",
            effect_name, intensity_text, flag(looping), source,
            distance and distance_text or "unknown", loop_id, flag(has_component)))
end

---------------------------------------------------------------------------------------------------
-- Hooks
---------------------------------------------------------------------------------------------------

local function event_hook(event_type)
    return function()
        Events.write(event_type, {})
    end
end

local pending_hooks = {
    { path = "/Game/Blueprints/RumbleFunctions.RumbleFunctions_C:Play World Rumble", callback = on_rumble },
    { path = PLAYER_CLASS .. ":Kill", callback = event_hook("died") },
    { path = PLAYER_CLASS .. ":Respawn", callback = event_hook("respawned") },
    { path = PLAYER_CLASS .. ":LowHealthHeartbeat", callback = event_hook("low_health_beat") },
}

local hook_loop_handle = nil

-- Registers each hook whose Blueprint function is loaded, and stops once none are left.
local function register_pending_hooks()
    for index = #pending_hooks, 1, -1 do
        local hook = pending_hooks[index]
        -- RegisterHook raises an error for a function that is not loaded, so look for it first.
        if StaticFindObject(hook.path):IsValid() then
            -- Removed even if registration fails, so that a hook can never be registered twice.
            table.remove(pending_hooks, index)
            local ok, message = pcall(RegisterHook, hook.path, guarded("hook " .. hook.path, hook.callback))
            if ok then
                Events.log("Hook registered: " .. hook.path)
            else
                Events.log("ERROR: could not register hook " .. hook.path .. ": " .. tostring(message))
            end
        end
    end

    if #pending_hooks == 0 then
        CancelDelayedAction(hook_loop_handle)
        return
    end

    if player_first_seen and os.clock() - player_first_seen >= HOOK_WARNING_SECONDS then
        for _, hook in ipairs(pending_hooks) do
            if not hook.warned then
                hook.warned = true
                Events.log(string.format(
                    "WARNING: function not found %d seconds after the player appeared: %s. " ..
                    "This is expected on the main menu. During play, a game update may have renamed it.",
                    HOOK_WARNING_SECONDS, hook.path))
            end
        end
    end
end

---------------------------------------------------------------------------------------------------
-- Alive loop
---------------------------------------------------------------------------------------------------

local last_alive_state = nil

-- Each part is guarded separately, so that a failure in one cannot stop the `alive` events.
local refresh_player = guarded("player lookup", refresh_player_controller)
local check_loops = guarded("loop tracking", end_finished_loops)

local function send_alive()
    refresh_player()
    check_loops()

    local has_player = get_player_pawn() ~= nil
    if has_player and not player_first_seen then
        player_first_seen = os.clock()
    end

    local ok, paused = pcall(is_game_paused)
    local paused_text, player_text = flag(ok and paused), flag(has_player)

    -- The file gets every event. The log gets only changes, because four lines a second would bury the rest.
    local state = "paused=" .. paused_text .. " player=" .. player_text
    local log_text = state ~= last_alive_state and state
    last_alive_state = state
    Events.write("alive", { paused_text, player_text }, log_text)
end

---------------------------------------------------------------------------------------------------
-- Startup
---------------------------------------------------------------------------------------------------

local temp_dir = os.getenv("TEMP")
Events.open(temp_dir and (temp_dir .. "\\" .. EVENT_FILE_NAME), Settings.log_events)
Events.write("session", { MOD_VERSION })

hook_loop_handle = LoopInGameThreadWithDelay(HOOK_RETRY_MS, guarded("hook registration", register_pending_hooks))
LoopInGameThreadWithDelay(ALIVE_INTERVAL_MS, guarded("alive loop", send_alive))
