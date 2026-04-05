-- meter.lua: Value tracking with min/max and threshold callbacks
-- Usage:
--   local Meter = require("meter")
--   local m = Meter.new({ min = -100, max = 100, value = 0 })
--   m:on("change", function(new_val, old_val) ... end)
--   m:on("min",    function() ... end)   -- fired when value hits min
--   m:on("max",    function() ... end)   -- fired when value hits max
--   m:add(15)
--   m:get()  -- 15

local Meter = {}
Meter.__index = Meter

function Meter.new(opts)
    local self = setmetatable({}, Meter)
    opts = opts or {}
    self._min = opts.min or 0
    self._max = opts.max or 100
    self._value = opts.value or 0
    self._callbacks = {}
    return self
end

function Meter:get()
    return self._value
end

function Meter:set(v)
    local old = self._value
    self._value = math.max(self._min, math.min(self._max, v))
    if self._value ~= old then
        self:_fire("change", self._value, old)
    end
    if self._value <= self._min then self:_fire("min") end
    if self._value >= self._max then self:_fire("max") end
end

function Meter:add(amount)
    self:set(self._value + amount)
end

function Meter:ratio()
    local range = self._max - self._min
    if range == 0 then return 0 end
    return (self._value - self._min) / range
end

function Meter:reset(value)
    self._value = value or 0
    self:_fire("change", self._value, self._value)
end

function Meter:on(event, fn)
    self._callbacks[event] = fn
end

function Meter:_fire(event, ...)
    if self._callbacks[event] then
        self._callbacks[event](...)
    end
end

return Meter
