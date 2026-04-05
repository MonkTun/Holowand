-- Pattern generation and formatting for Cauldron Chaos

local M = {}

M.DIRECTIONS = { "up", "down", "left", "right" }
M.DIR_ARROWS = { up = "^", down = "v", left = "<", right = ">" }

M.BASE_PATTERN_LEN  = 3
M.MAX_PATTERN_LEN   = 8
M.PATTERN_TIME_BASE = 8     -- seconds for base length
M.PATTERN_TIME_PER  = 1.5   -- extra seconds per additional step
M.PATTERN_TIME_MIN  = 2     -- floor: never less than 2 seconds

function M.generate(round, streak_count)
    local len = M.BASE_PATTERN_LEN + math.floor((round - 1) / 2) + math.floor(math.abs(streak_count) / 3)
    if len > M.MAX_PATTERN_LEN then len = M.MAX_PATTERN_LEN end
    local seq = {}
    for i = 1, len do
        seq[i] = M.DIRECTIONS[math.random(1, 4)]
    end
    return seq
end

function M.time_limit(seq, streak_count)
    local base = M.PATTERN_TIME_BASE + (#seq - M.BASE_PATTERN_LEN) * M.PATTERN_TIME_PER
    local abs_streak = math.abs(streak_count or 0)
    local decay = math.pow(0.75, abs_streak)
    return math.max(M.PATTERN_TIME_MIN, M.PATTERN_TIME_MIN + (base - M.PATTERN_TIME_MIN) * decay)
end

function M.format(seq, step)
    step = step or 0
    local parts = {}
    for i, d in ipairs(seq) do
        if i <= step then
            table.insert(parts, "[" .. M.DIR_ARROWS[d] .. "]")
        else
            table.insert(parts, " " .. M.DIR_ARROWS[d] .. " ")
        end
    end
    return table.concat(parts, "")
end

return M
