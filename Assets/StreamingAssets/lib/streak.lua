-- streak.lua: Consecutive success/failure tracking with multiplier
-- Usage:
--   local Streak = require("streak")
--   local s = Streak.new({ base_mult = 1.0, per_hit = 0.5, per_miss = 0.75 })
--   s:hit()   -- streak = 1,  multiplier = 1.5
--   s:hit()   -- streak = 2,  multiplier = 2.0
--   s:miss()  -- streak = -1, multiplier = 1.75
--   s:miss()  -- streak = -2, multiplier = 2.5

local Streak = {}
Streak.__index = Streak

function Streak.new(opts)
    local self = setmetatable({}, Streak)
    opts = opts or {}
    self._count = 0               -- positive = success streak, negative = fail streak
    self._base_mult = opts.base_mult or 1.0
    self._per_hit = opts.per_hit or 0.5    -- added per consecutive success
    self._per_miss = opts.per_miss or 0.75  -- added per consecutive failure (ramps faster)
    self._callbacks = {}
    return self
end

function Streak:hit()
    if self._count < 0 then
        self._count = 1  -- reset on direction change
    else
        self._count = self._count + 1
    end
    self:_fire("change", self._count, self:multiplier())
end

function Streak:miss()
    if self._count > 0 then
        self._count = -1
    else
        self._count = self._count - 1
    end
    self:_fire("change", self._count, self:multiplier())
end

function Streak:current()
    return self._count
end

function Streak:multiplier()
    local abs = math.abs(self._count)
    if abs == 0 then return self._base_mult end
    if self._count > 0 then
        return self._base_mult + (abs - 1) * self._per_hit
    else
        return self._base_mult + (abs - 1) * self._per_miss
    end
end

function Streak:reset()
    self._count = 0
    self:_fire("change", 0, self._base_mult)
end

function Streak:reduce(amount)
    if self._count > 0 then
        self._count = math.max(0, self._count - amount)
    elseif self._count < 0 then
        self._count = math.min(0, self._count + amount)
    end
    self:_fire("change", self._count, self:multiplier())
end

function Streak:on(event, fn)
    self._callbacks[event] = fn
end

function Streak:_fire(event, ...)
    if self._callbacks[event] then
        self._callbacks[event](...)
    end
end

return Streak
