-- deck.lua: Card deck with shuffle, draw, discard
-- Usage:
--   local Deck = require("deck")
--   local d = Deck.new({
--       { name = "Fireball", damage = 10 },
--       { name = "Shield",   block = 5 },
--   })
--   d:shuffle()
--   local card = d:draw()   -- removes and returns top card
--   d:discard(card)          -- puts in discard pile
--   d:reshuffle()            -- shuffles discard back into draw pile

local Deck = {}
Deck.__index = Deck

function Deck.new(cards)
    local self = setmetatable({}, Deck)
    self._draw = {}
    self._discard = {}
    if cards then
        for _, c in ipairs(cards) do
            table.insert(self._draw, c)
        end
    end
    return self
end

function Deck:shuffle()
    local n = #self._draw
    for i = n, 2, -1 do
        local j = math.random(1, i)
        self._draw[i], self._draw[j] = self._draw[j], self._draw[i]
    end
end

function Deck:draw()
    if #self._draw == 0 then
        self:reshuffle()
    end
    if #self._draw == 0 then return nil end
    return table.remove(self._draw)
end

function Deck:draw_n(n)
    local hand = {}
    for i = 1, n do
        local card = self:draw()
        if card then table.insert(hand, card) end
    end
    return hand
end

function Deck:discard(card)
    table.insert(self._discard, card)
end

function Deck:reshuffle()
    for _, c in ipairs(self._discard) do
        table.insert(self._draw, c)
    end
    self._discard = {}
    self:shuffle()
end

function Deck:remaining()
    return #self._draw
end

function Deck:peek()
    if #self._draw == 0 then return nil end
    return self._draw[#self._draw]
end

function Deck:add(card)
    table.insert(self._draw, card)
end

return Deck
