-- fsm.lua: Finite state machine for game phases
-- Usage:
--   local FSM = require("fsm")
--   local sm = FSM.new({
--       menu  = { enter = function() ... end, update = function(dt) ... end, exit = function() ... end },
--       play  = { enter = function() ... end, update = function(dt) ... end },
--   }, "menu")
--   -- In on_update: sm:update(dt)
--   -- Transition:  sm:go("play", arg1, arg2)

local FSM = {}
FSM.__index = FSM

function FSM.new(states, initial)
    local self = setmetatable({}, FSM)
    self._states = states or {}
    self._current = nil
    self._name = nil
    if initial then
        self:go(initial)
    end
    return self
end

function FSM:go(name, ...)
    if self._current and self._current.exit then
        self._current.exit()
    end
    self._name = name
    self._current = self._states[name]
    if self._current and self._current.enter then
        self._current.enter(...)
    end
end

function FSM:update(dt)
    if self._current and self._current.update then
        self._current.update(dt)
    end
end

function FSM:current()
    return self._name
end

function FSM:is(name)
    return self._name == name
end

return FSM
