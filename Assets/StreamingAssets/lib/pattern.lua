-- pattern.lua: Gesture sequence matching
-- Usage:
--   local Pattern = require("pattern")
--   local p = Pattern.new({"up", "right", "down"}, { time_limit = 5 })
--   p:on("match",    function(elapsed) ... end)
--   p:on("fail",     function(reason, step, total) ... end)
--   p:on("progress", function(step, total, direction) ... end)
--   p:start()
--   -- In on_update: p:update(dt)
--   -- On swing event: p:input("up")

local Pattern = {}
Pattern.__index = Pattern

function Pattern.new(sequence, opts)
    local self = setmetatable({}, Pattern)
    self.sequence = sequence or {}
    self.time_limit = (opts and opts.time_limit) or 10
    self.max_mistakes = (opts and opts.max_mistakes) or 3
    self._step = 0
    self._mistakes = 0
    self._active = false
    self._elapsed = 0
    self._callbacks = {}
    return self
end

function Pattern:start()
    self._step = 0
    self._mistakes = 0
    self._active = true
    self._elapsed = 0
    self:_fire("start", self.sequence)
end

function Pattern:stop()
    self._active = false
end

function Pattern:is_active()
    return self._active
end

function Pattern:progress()
    return self._step, #self.sequence
end

function Pattern:remaining()
    local r = {}
    for i = self._step + 1, #self.sequence do
        table.insert(r, self.sequence[i])
    end
    return r
end

function Pattern:update(dt)
    if not self._active then return end
    self._elapsed = self._elapsed + dt
    if self._elapsed >= self.time_limit then
        self._active = false
        self:_fire("fail", "timeout", self._step, #self.sequence)
    end
end

function Pattern:input(direction)
    if not self._active then return end
    self._step = self._step + 1
    local expected = self.sequence[self._step]
    if direction == expected then
        self:_fire("progress", self._step, #self.sequence, direction)
        if self._step >= #self.sequence then
            self._active = false
            self:_fire("match", self._elapsed)
        end
    else
        self._step = self._step - 1  -- don't advance on wrong input
        self:_fire("mistake", self._step, #self.sequence)
    end
end

function Pattern:on(event, fn)
    self._callbacks[event] = fn
end

function Pattern:_fire(event, ...)
    if self._callbacks[event] then
        self._callbacks[event](...)
    end
end

return Pattern
