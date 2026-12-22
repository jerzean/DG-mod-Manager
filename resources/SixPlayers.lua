-- Dumpster Gang Six Players 0.2.1
-- UE4SS 4.0.0, Dumpster Gang 1.0.2.1 (Steam 27465015), UE 5.8.
-- Changes local lobby capacity. No networking, downloads, or save-file edits.

local MAX_PLAYERS = 6
local PREFIX = "[DumpsterGangSixPlayers] "
local reportedErrors = {}
local installedHooks = {}
local lastSessionRequest = "No session creation observed yet."
local lastAdvertisement = "No MaxPlayers advertisement observed yet."
local advertisementCount = 0

local function log(message)
    print(PREFIX .. message .. "\n")
end

if type(MAX_PLAYERS) ~= "number" or MAX_PLAYERS % 1 ~= 0 or MAX_PLAYERS < 1 or MAX_PLAYERS > 999 then
    log("ERROR MAX_PLAYERS must be an integer from 1 to 999. Mod not started.")
    return
end

local function guarded(label, callback)
    local ok, result = pcall(callback)
    if not ok and not reportedErrors[label] then
        reportedErrors[label] = true
        log("ERROR " .. label .. ": " .. tostring(result))
    end
    return ok, result
end

-- Names and property types were read from this game's reflection data.
-- Only these capacity fields are changed; player counts are never fabricated.
local targets = {
    {
        path = "/Game/BP/Online/BP_OnlineManager.BP_OnlineManager_C",
        name = "BP_OnlineManager_C",
        fields = {"CachedMaxPlayers"},
        instancesOnly = true,
    },
    {
        path = "/Game/BP/BP_GameInstance.BP_GameInstance_C",
        name = "BP_GameInstance_C",
        fields = {"MaxPlayers"},
    },
    {
        path = "/Game/UI/HostMenu.HostMenu_C",
        name = "HostMenu_C",
        fields = {"MaxPlayers", "MaxNumOfPlayers"},
    },
    {
        path = "/Game/UI/UI_PlayMenu.UI_PlayMenu_C",
        name = "UI_PlayMenu_C",
        fields = {"PlayerLimit"},
    },
    {
        path = "/Game/UI/UI_PlaytestServerCreationSimplified.UI_PlaytestServerCreationSimplified_C",
        name = "UI_PlaytestServerCreationSimplified_C",
        fields = {"PlayerLimit"},
    },
    {
        path = "/Script/Engine.GameSession",
        name = "GameSession",
        fields = {"MaxPlayers"},
    },
    {
        path = "/Script/AdvancedSessions.LobbyReservationGameMode",
        name = "LobbyReservationGameMode",
        fields = {"MaxLobbyPlayers"},
    },
}

local function patchObject(object, target)
    if not object or not object:IsValid() or not object:IsA(target.path) then
        return
    end

    for _, field in ipairs(target.fields) do
        guarded(target.name .. "." .. field, function()
            local oldValue = object[field]
            if type(oldValue) ~= "number" then
                error("Expected numeric capacity; refusing to change this property.")
            end
            if oldValue ~= MAX_PLAYERS then
                object[field] = MAX_PLAYERS
                if object[field] ~= MAX_PLAYERS then
                    error("Capacity did not read back as " .. MAX_PLAYERS .. ".")
                end
                log(object:GetFullName() .. "." .. field .. ": "
                    .. tostring(oldValue) .. " -> " .. tostring(MAX_PLAYERS))
            end
        end)
    end
end

local function patchDefaults(target)
    if target.instancesOnly then return end
    local class = StaticFindObject(target.path)
    if class and class:IsValid() then
        patchObject(class:GetCDO(), target)
    end
end

local function refresh()
    for _, target in ipairs(targets) do
        guarded("refresh " .. target.name, function()
            patchDefaults(target)
            for _, object in ipairs(FindAllOf(target.name) or {}) do
                patchObject(object, target)
            end
        end)
    end
end

local function setSessionCapacity(publicConnections, privateConnections, label, isUpdate)
    guarded(label .. " parameters", function()
        local oldPublic = publicConnections:get()
        local oldPrivate = privateConnections and privateConnections:get() or 0
        if type(oldPublic) ~= "number" or type(oldPrivate) ~= "number" then
            error("Unexpected connection parameter type; capacity unchanged.")
        end
        -- Advanced Sessions uses zero to mean "leave capacity unchanged" on updates.
        if isUpdate and oldPublic <= 0 then
            return
        end
        publicConnections:set(MAX_PLAYERS)
        if privateConnections then
            privateConnections:set(0)
        end
        if publicConnections:get() ~= MAX_PLAYERS
            or (privateConnections and privateConnections:get() ~= 0) then
            error("Session parameters failed readback.")
        end
        local request = label .. ": public " .. tostring(oldPublic)
            .. ", private " .. tostring(oldPrivate) .. " -> public " .. MAX_PLAYERS .. ", private 0"
        if request ~= lastSessionRequest then log(request) end
        lastSessionRequest = request
        refresh()
    end)
end

-- The lobby advertises MaxPlayers independently of its public connection count.
-- Patch only that exact setting while the game constructs it, before the session
-- request receives its already-built ExtraSettings array. Never change CurrentPlayers.
local function textOf(value)
    if type(value) == "string" then return value end
    return value:ToString()
end

local function advertise(key, value, isString)
    guarded("MaxPlayers advertisement", function()
        local name = textOf(key:get())
        if name:lower() ~= "maxplayers" then return end
        local current = value:get()
        local old = isString and textOf(current) or current
        if (isString and not old:match("^%d+$")) or (not isString and type(old) ~= "number") then
            error("Unexpected MaxPlayers value; advertisement unchanged.")
        end
        local desired = isString and tostring(MAX_PLAYERS) or MAX_PLAYERS
        if old ~= desired then
            value:set(desired)
            local actual = value:get()
            if (isString and textOf(actual) or actual) ~= desired then
                error("MaxPlayers advertisement failed readback.")
            end
        end
        advertisementCount = advertisementCount + 1
        local message = "Advertised MaxPlayers parameter (" .. (isString and "string" or "int")
            .. "): " .. tostring(old) .. " -> " .. tostring(desired)
        if message ~= lastAdvertisement then log(message) end
        lastAdvertisement = message
    end)
end

local function installHook(path, callback)
    if installedHooks[path] then
        return
    end
    local functionObject = StaticFindObject(path)
    if not functionObject or not functionObject:IsValid() then
        return -- A later refresh can register it after its class loads.
    end
    local ok = guarded("hook " .. path, function()
        RegisterHook(path, callback)
    end)
    if ok then
        installedHooks[path] = true
        log("Registered " .. path)
    end
end

local function installSessionHooks()
    installHook("/Script/AdvancedSessions.AdvancedSessionsLibrary:MakeLiteralSessionPropertyString",
        function(context, key, value) advertise(key, value, true) end)
    installHook("/Script/AdvancedSessions.AdvancedSessionsLibrary:MakeLiteralSessionPropertyInt",
        function(context, key, value) advertise(key, value, false) end)
    installHook("/Script/AdvancedSessions.CreateSessionCallbackProxyAdvanced:CreateAdvancedSession",
        function(context, worldContext, extraSettings, playerController, publicConnections, privateConnections)
            setSessionCapacity(publicConnections, privateConnections, "CreateAdvancedSession", false)
        end)

    installHook("/Script/OnlineSubsystemUtils.CreateSessionCallbackProxy:CreateSession",
        function(context, worldContext, playerController, publicConnections)
            setSessionCapacity(publicConnections, nil, "CreateSession", false)
        end)

    installHook("/Script/AdvancedSessions.UpdateSessionCallbackProxyAdvanced:UpdateSession",
        function(context, worldContext, extraSettings, publicConnections, privateConnections)
            setSessionCapacity(publicConnections, privateConnections, "UpdateSession", true)
        end)
end

for _, target in ipairs(targets) do
    -- Class defaults are already loaded before the game creates its lobby UI.
    guarded("defaults " .. target.name, function() patchDefaults(target) end)
    guarded("watch " .. target.name, function()
        NotifyOnNewObject(target.path, function(object)
            ExecuteInGameThread(function()
                guarded("new " .. target.name, function() patchObject(object, target) end)
            end)
        end)
    end)
end

installSessionHooks()
ExecuteInGameThread(refresh)
RegisterInitGameStatePostHook(function()
    refresh()
    installSessionHooks()
end)

-- Catch UI reconstruction and capacity values reapplied during map changes.
LoopInGameThreadWithDelay(2000, function()
    refresh()
    installSessionHooks()
end)

RegisterKeyBind(Key.F8, function()
    ExecuteInGameThread(function()
        refresh()
        log("Requested capacity: " .. MAX_PLAYERS .. " players total, including the host.")
        log(lastSessionRequest)
        log(lastAdvertisement .. " (observed " .. advertisementCount .. " times)")
        for _, manager in ipairs(FindAllOf("BP_OnlineManager_C") or {}) do
            if manager:IsValid() then log("Online manager CachedMaxPlayers=" .. tostring(manager.CachedMaxPlayers)) end
        end
        local instances = FindAllOf("BP_GameInstance_C") or {}
        for _, instance in ipairs(instances) do
            if instance:IsValid() then
                log("Game instance MaxPlayers=" .. tostring(instance.MaxPlayers))
            end
        end
        for _, mode in ipairs(FindAllOf("LobbyReservationGameMode") or {}) do
            if mode:IsValid() then log("Game mode MaxLobbyPlayers=" .. tostring(mode.MaxLobbyPlayers)) end
        end
        for _, session in ipairs(FindAllOf("GameSession") or {}) do
            if session:IsValid() then log("Game session MaxPlayers=" .. tostring(session.MaxPlayers)) end
        end
        local count = 0
        for _ in pairs(installedHooks) do count = count + 1 end
        log("Session hooks registered=" .. count .. "/5")
        if count ~= 5 then log("WARNING Some session hooks are unavailable. Check the Registered lines above.") end
        log("These diagnostics do not prove that a full lobby successfully joined.")
    end)
end)

log("Loaded v0.2.1. Target: game 1.0.2.1 / Steam 27465015. Host a NEW lobby. F8 writes capacity diagnostics to UE4SS.log.")
