-- turns.lua: Turn-based multiplayer management
-- Usage:
--   local Turns = require("turns")
--   local tm = Turns.new()
--   tm:add_player("Alice", { side = "front" })
--   tm:add_player("Bob",   { side = "right" })
--   tm:on("turn_start", function(player, round) ... end)
--   tm:on("eliminate",   function(player) ... end)
--   tm:on("game_over",   function(winner) ... end)
--   tm:next_turn()  -- starts first turn

local Turns = {}
Turns.__index = Turns

function Turns.new()
    local self = setmetatable({}, Turns)
    self.players = {}       -- array of {name, score, alive, ...custom}
    self.current_index = 0
    self.direction = 1      -- 1=forward, -1=reverse
    self.round = 0
    self._skip_next = false
    self._callbacks = {}
    return self
end

function Turns:add_player(name, data)
    local player = { name = name, score = 0, alive = true, index = #self.players + 1 }
    if data then
        for k, v in pairs(data) do player[k] = v end
    end
    table.insert(self.players, player)
    return player
end

function Turns:current_player()
    if self.current_index == 0 then return nil end
    return self.players[self.current_index]
end

function Turns:alive_count()
    local n = 0
    for _, p in ipairs(self.players) do
        if p.alive then n = n + 1 end
    end
    return n
end

function Turns:get_alive()
    local result = {}
    for _, p in ipairs(self.players) do
        if p.alive then table.insert(result, p) end
    end
    return result
end

function Turns:next_turn()
    if self:alive_count() < 2 then
        local alive = self:get_alive()
        self:_fire("game_over", alive[1])
        return nil
    end

    -- advance to next alive player
    repeat
        self.current_index = self.current_index + self.direction
        if self.current_index > #self.players then self.current_index = 1 end
        if self.current_index < 1 then self.current_index = #self.players end
    until self.players[self.current_index].alive

    -- handle skip
    if self._skip_next then
        self._skip_next = false
        local skipped = self:current_player()
        self:_fire("skip", skipped)
        return self:next_turn()
    end

    -- track rounds (when we wrap back to first alive player)
    local first_alive = nil
    for i, p in ipairs(self.players) do
        if p.alive then first_alive = i; break end
    end
    if self.current_index == first_alive then
        self.round = self.round + 1
    end

    self:_fire("turn_start", self:current_player(), self.round)
    return self:current_player()
end

function Turns:eliminate(player)
    player.alive = false
    self:_fire("eliminate", player)
end

function Turns:reverse()
    self.direction = self.direction * -1
    self:_fire("reverse")
end

function Turns:skip()
    self._skip_next = true
end

function Turns:add_score(player, amount)
    player.score = player.score + amount
end

function Turns:on(event, fn)
    self._callbacks[event] = fn
end

function Turns:_fire(event, ...)
    if self._callbacks[event] then
        self._callbacks[event](...)
    end
end

return Turns
