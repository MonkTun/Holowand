-- hud.lua: Named UI element management across pepper's ghost sides
-- Depends on holo.side.text / holo.side.remove / holo.ui.text / holo.ui.remove
-- Usage:
--   local HUD = require("hud")
--   local h = HUD.new()
--   h:set("front", "score", "Score: 0", { size = 48, anchor_y = 0.9 })
--   h:set("front", "score", "Score: 10", { size = 48, anchor_y = 0.9 })  -- updates
--   h:remove("front", "score")
--   h:clear("front")
--   h:clear_all()
--   h:set_3d("title", "HELLO", { y = 3, spin = 30 })

local HUD = {}
HUD.__index = HUD

function HUD.new()
    local self = setmetatable({}, HUD)
    self._sides = {}     -- [side][key] = handle
    self._world = {}     -- [key] = handle
    return self
end

function HUD:set(side, key, text, opts)
    if not self._sides[side] then self._sides[side] = {} end
    -- remove old if exists
    if self._sides[side][key] then
        holo.side.remove(self._sides[side][key])
    end
    self._sides[side][key] = holo.side.text(side, text, opts)
    return self._sides[side][key]
end

function HUD:get_handle(side, key)
    if not self._sides[side] then return nil end
    return self._sides[side][key]
end

function HUD:remove(side, key)
    if not self._sides[side] then return end
    if self._sides[side][key] then
        holo.side.remove(self._sides[side][key])
        self._sides[side][key] = nil
    end
end

function HUD:clear(side)
    if not self._sides[side] then return end
    for key, handle in pairs(self._sides[side]) do
        holo.side.remove(handle)
    end
    self._sides[side] = {}
end

function HUD:clear_all()
    for side, _ in pairs(self._sides) do
        self:clear(side)
    end
    for key, handle in pairs(self._world) do
        holo.ui.remove(handle)
    end
    self._world = {}
end

function HUD:set_3d(key, text, opts)
    if self._world[key] then
        holo.ui.remove(self._world[key])
    end
    self._world[key] = holo.ui.text(text, opts)
    return self._world[key]
end

function HUD:remove_3d(key)
    if self._world[key] then
        holo.ui.remove(self._world[key])
        self._world[key] = nil
    end
end

return HUD
