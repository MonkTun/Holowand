-- Cauldron Chaos: Competitive multiplayer cauldron-brewing party game
-- Players take turns casting spell patterns. Success stabilizes the cauldron,
-- failure destabilizes it. Spell cards add strategic depth. Cauldron at -100
-- eliminates the caster; reaching 100 wins outright.

local FSM     = require("fsm")
local Turns   = require("turns")
local Pattern = require("pattern")
local Meter   = require("meter")
local Streak  = require("streak")
local Deck    = require("deck")
local HUD     = require("hud")

-- ============================================================
-- Constants
-- ============================================================

local SIDES = { "front", "right", "back", "left" }
local SIDE_NAMES = { front = "Player 1", right = "Player 2", back = "Player 3", left = "Player 4" }
local DIRECTIONS = { "up", "down", "left", "right" }
local DIR_ARROWS = { up = "^", down = "v", left = "<", right = ">" }

local BASE_PATTERN_LEN  = 3
local MAX_PATTERN_LEN   = 8
local PATTERN_TIME_BASE = 8     -- seconds for base length
local PATTERN_TIME_PER  = 1.5   -- extra seconds per additional step

local SUCCESS_POINTS = 10
local FAIL_POINTS    = -25
local METER_MIN      = -100
local METER_MAX      = 100

local INTRO_DURATION  = 3.0
local RESULT_DURATION = 2.5
local ELIM_DURATION   = 3.0

-- ============================================================
-- Spell ingredients (card effects)
-- ============================================================

local function make_ingredients()
    local ingredients = {}
    -- 3 copies of each to fill the deck
    local templates = {
        {
            name = "Volatile Essence",
            desc = "Next fail = double penalty",
            on_success = function(g) end,
            on_fail = function(g) end,
            on_draw = function(g)
                g.volatile_active = true
            end,
        },
        {
            name = "Second Stir",
            desc = "Success = extra turn",
            on_success = function(g)
                g.extra_turn = true
            end,
            on_fail = function(g) end,
        },
        {
            name = "Pungent Fumes",
            desc = "Success = skip next player",
            on_success = function(g)
                g.turn_mgr:skip()
            end,
            on_fail = function(g) end,
        },
        {
            name = "Cursed Root",
            desc = "Success = reverse turn order",
            on_success = function(g)
                g.turn_mgr:reverse()
            end,
            on_fail = function(g) end,
        },
        {
            name = "Stabilizing Salt",
            desc = "Success = reduce streak pressure",
            on_success = function(g)
                g.streak:reduce(2)
            end,
            on_fail = function(g) end,
        },
        {
            name = "Mimic Hex",
            desc = "Next player repeats your pattern",
            on_success = function(g)
                g.mimic_pattern = g.current_sequence
            end,
            on_fail = function(g)
                g.mimic_pattern = g.current_sequence
            end,
        },
    }
    for _, t in ipairs(templates) do
        for i = 1, 3 do
            local card = {}
            for k, v in pairs(t) do card[k] = v end
            table.insert(ingredients, card)
        end
    end
    return ingredients
end

-- ============================================================
-- Pattern generation
-- ============================================================

local function generate_pattern(round, streak_count)
    local len = BASE_PATTERN_LEN + math.floor((round - 1) / 2) + math.floor(math.abs(streak_count) / 3)
    if len > MAX_PATTERN_LEN then len = MAX_PATTERN_LEN end
    local seq = {}
    for i = 1, len do
        seq[i] = DIRECTIONS[math.random(1, 4)]
    end
    return seq
end

local PATTERN_TIME_MIN = 2  -- floor: never less than 2 seconds

local function pattern_time_limit(seq, streak_count)
    local base = PATTERN_TIME_BASE + (#seq - BASE_PATTERN_LEN) * PATTERN_TIME_PER
    -- exponential decay: each streak step halves the remaining time above minimum
    local abs_streak = math.abs(streak_count or 0)
    local decay = math.pow(0.75, abs_streak)
    return math.max(PATTERN_TIME_MIN, PATTERN_TIME_MIN + (base - PATTERN_TIME_MIN) * decay)
end

local function format_pattern(seq, step)
    step = step or 0
    local parts = {}
    for i, d in ipairs(seq) do
        if i <= step then
            table.insert(parts, "[" .. DIR_ARROWS[d] .. "]")
        else
            table.insert(parts, " " .. DIR_ARROWS[d] .. " ")
        end
    end
    return table.concat(parts, "")
end

-- ============================================================
-- Game state (single table passed to card effects)
-- ============================================================

local g = {}        -- populated in on_start
local sm            -- FSM instance
local elapsed = 0

-- ============================================================
-- Visual helpers
-- ============================================================

local cauldron_body
local hud
local gauge_handles = {}  -- [side] = handle for Guage UI prefab

local function update_cauldron_visual()
    if not cauldron_body then return end
    local val = g.meter:get()
    local abs_val = math.abs(val)

    -- scale pulse when unstable
    if val < -50 then
        local pulse = 3.0 + math.sin(elapsed * 8) * 0.15
        holo.scale(cauldron_body, pulse)
    else
        holo.scale(cauldron_body, 3.0)
    end

    -- tension: ramps when |meter| > 33, maps 33-100 → 0-1
    local tension = math.max(0, (abs_val - 33) / 67)
    holo.set_music("music",    { pitch = 1.0 + tension * 0.5 })
    holo.set_music("ambience", { volume = 0.1 + tension * 0.9 })
end

local function spawn_gauges()
    for _, p in ipairs(g.turn_mgr.players) do
        if p.alive then
            gauge_handles[p.side] = holo.side.prefab(p.side, "Guage", {
                anchor_x = 0.5, anchor_y = 0.05,
            })
        end
    end
end

local function update_meter_hud()
    local ratio = g.meter:ratio()
    local val = g.meter:get()
    local color = val < -50 and "#FF4444" or (val > 50 and "#44FF44" or "#FFAA00")

    for side, handle in pairs(gauge_handles) do
        holo.side.set_fill(handle, "fill", ratio)
        holo.side.set_color(handle, "fill", color)
    end
end

local function clear_center_text()
    hud:remove_3d("center")
end

local function show_inactive_sides()
    local active_sides = {}
    for _, p in ipairs(g.turn_mgr.players) do
        if p.alive then active_sides[p.side] = true end
    end
    for _, side in ipairs(SIDES) do
        if not active_sides[side] then
            hud:set(side, "inactive", "X", {
                size = 120, color = "#FF0000", anchor_x = 0.5, anchor_y = 0.5,
            })
        end
    end
end

local function clear_inactive_sides()
    for _, side in ipairs(SIDES) do
        hud:remove(side, "inactive")
    end
end

-- ============================================================
-- Swing event routing
-- ============================================================

local SWING_COOLDOWN = 0.4  -- seconds between accepted pattern inputs

local function on_any_swing(direction)
    if sm:is("lobby") then
        return
    end
    if sm:is("turn_play") and g.play_grace <= 0 and g.pattern_matcher and g.pattern_matcher:is_active() then
        -- cooldown so the hand returning to neutral doesn't register as a wrong swing
        if elapsed < (g.last_pattern_input or 0) + SWING_COOLDOWN then return end
        g.last_pattern_input = elapsed
        g.pattern_matcher:input(direction)
    end
end

-- ============================================================
-- FSM states
-- ============================================================

local states = {}

-- LOBBY: swing up/down to set player count, circle to start
local LOBBY_SWING_COOLDOWN = 1.0

states.lobby = {
    enter = function()
        g.player_count = 2
        g.lobby_last_swing = -1
        g.lobby_wobble_dir = 1

        -- hud:set_3d("center", "CAULDRON CHAOS", { y = 3, size = 1.5 })
        hud:set_3d("player_count", g.player_count, { y = 0, size = 4 })

        holo.play_music("lobby_music", { loop = true })
        g.lobby_vo_count = 0
        local function play_lobby_vo()
            g.lobby_vo_count = g.lobby_vo_count + 1
            holo.play_sound("vo_player_count")
            holo.after(12.0, function()
                if not sm:is("lobby") then return end
                if g.lobby_vo_count <= 1 then
                    holo.play_sound("vo_lobby_start")
                else
                    holo.play_sound("vo_lobby_start2")
                end
                holo.after(12.0, function()
                    if not sm:is("lobby") then return end
                    play_lobby_vo()
                end)
            end)
        end
        holo.after(1.5, function()
            if not sm:is("lobby") then return end
            play_lobby_vo()
        end)

        -- button press cycles player count: 2 → 3 → 4 → 2 → ...
        g.lobby_on_button = function()
            g.player_count = (g.player_count - 2 + 1) % 3 + 2  -- 2→3→4→2
            holo.play_sound("whoosh")
            hud:set_3d("player_count", g.player_count, { y = 0, size = 4 })
        end

        -- swings ignored in lobby (only button and circle used)
        g.lobby_on_swing = function(direction)
        end
    end,
    update = function(dt)
        -- gentle wobble on the player count text
        local handle = hud._world and hud._world["player_count"]
        if handle then
            local angle = math.sin(elapsed * 2) * 20
            holo.rotate(handle, { x = 0, y = angle, z = 0 })
        end
    end,
    exit = function()
        holo.fade_out_all(0.5)
        hud:clear_all()
        clear_center_text()
        hud:remove_3d("player_count")
    end,
}

-- INTRO: cinematic cauldron entrance
local INTRO_SPAWN_Y     = -6    -- start low
local INTRO_SPAWN_SCALE = 6     -- start big
local INTRO_DURATION_S  = 12

states.intro = {
    enter = function()
        g.state_timer = 0

        -- spawn cauldron big and low
        cauldron_body = holo.spawn("Cauldron_01", { x = 0, y = INTRO_SPAWN_Y, z = 0 })
        holo.scale(cauldron_body, INTRO_SPAWN_SCALE)

        -- tween to final position and scale
        holo.tween(cauldron_body, { y = -2 }, INTRO_DURATION_S, "ease_out")
        holo.tween(cauldron_body, { scale = 3 }, INTRO_DURATION_S, "ease_out")

        -- show X on sides with no player
        show_inactive_sides()

        holo.play_sound("vo_intro")
    end,
    update = function(dt)
        g.state_timer = g.state_timer + dt
        if g.state_timer >= INTRO_DURATION_S then
            sm:go("game_begin")
        end
    end,
    exit = function()
        -- snap to final values in case tween hasn't finished
        holo.move(cauldron_body, { x = 0, y = -2, z = 0 })
        holo.scale(cauldron_body, 3)
        holo.fade_out_all(0.5)
    end,
}

-- GAME_BEGIN: start music and transition to first round
states.game_begin = {
    enter = function()
        -- start game music and boiling ambience
        holo.play_music("game_music", { loop = true, volume = 0.5, pitch = 1.0, channel = "music" })
        holo.play_music("boiling",    { loop = true, volume = 0.1, channel = "ambience" })

        g.turn_mgr:next_turn()
        sm:go("round_start")
    end,
}

-- ROUND_START: brief round announcement
states.round_start = {
    enter = function()
        g.state_timer = 0
        local round = g.turn_mgr.round
        hud:set_3d("center", "Round " .. round, { y = 3, size = 1.5, animate = true })

        -- spawn gauge UI on first round
        if not g.gauges_spawned then
            spawn_gauges()
            g.gauges_spawned = true
        end

        show_inactive_sides()

        for _, p in ipairs(g.turn_mgr:get_alive()) do
            hud:set(p.side, "round", "Round " .. round, {
                size = 60, color = "#FFFFFF", anchor_x = 0.5, anchor_y = 0.5,
            })
        end
        update_meter_hud()
    end,
    update = function(dt)
        g.state_timer = g.state_timer + dt
        if g.state_timer >= 2.0 then
            sm:go("turn_intro")
        end
    end,
    exit = function()
        clear_center_text()
        for _, p in ipairs(g.turn_mgr:get_alive()) do
            hud:remove(p.side, "round")
        end
    end,
}

-- TURN_INTRO: show player, card, and pattern
states.turn_intro = {
    enter = function()
        g.state_timer = 0
        local player = g.turn_mgr:current_player()
        holo.side.set(player.side)

        holo.play_sound("game_player_" .. player.index)

        -- draw ingredient card
        g.current_card = g.ingredient_deck:draw()
        g.ingredient_deck:discard(g.current_card)

        -- generate pattern (or use mimic)
        if g.mimic_pattern then
            g.current_sequence = g.mimic_pattern
            g.mimic_pattern = nil
        else
            g.current_sequence = generate_pattern(g.turn_mgr.round, g.streak:current())
        end

        -- apply draw-time effects
        if g.current_card.on_draw then
            g.current_card.on_draw(g)
        end

        -- show intro on player's side
        hud:set(player.side, "turn_label", "Your turn, " .. player.name .. "!", {
            size = 44, color = "#FFFF00", anchor_x = 0.5, anchor_y = 0.85,
        })
        hud:set(player.side, "card_name", g.current_card.name, {
            size = 36, color = "#FF8800", anchor_x = 0.5, anchor_y = 0.65,
        })
        hud:set(player.side, "card_desc", g.current_card.desc, {
            size = 24, color = "#CCAA66", anchor_x = 0.5, anchor_y = 0.55,
        })

        -- show on other sides who is playing
        for _, p in ipairs(g.turn_mgr:get_alive()) do
            if p ~= player then
                hud:set(p.side, "watching", player.name .. "'s turn", {
                    size = 36, color = "#888888", anchor_x = 0.5, anchor_y = 0.7,
                })
            end
        end

        holo.play_sound("whoosh")
        update_meter_hud()
    end,
    update = function(dt)
        g.state_timer = g.state_timer + dt
        if g.state_timer >= INTRO_DURATION then
            sm:go("turn_play")
        end
    end,
    exit = function()
        local player = g.turn_mgr:current_player()
        hud:remove(player.side, "turn_label")
        hud:remove(player.side, "card_name")
        hud:remove(player.side, "card_desc")
        for _, p in ipairs(g.turn_mgr:get_alive()) do
            if p ~= player then
                hud:remove(p.side, "watching")
            end
        end
    end,
}

-- TURN_PLAY: active pattern matching
states.turn_play = {
    enter = function()
        g.play_grace = 0.3  -- ignore inputs for first 0.3s to avoid stale swings
        g.play_pattern_shown = false
        g.last_pattern_input = -1
        local player = g.turn_mgr:current_player()
        local seq = g.current_sequence
        local time_limit = pattern_time_limit(seq, g.streak:current())

        g.pattern_matcher = Pattern.new(seq, { time_limit = time_limit })

        g.pattern_matcher:on("progress", function(step, total, dir)
            holo.play_sound("whoosh")
            hud:set(player.side, "pattern", "Pattern: " .. format_pattern(seq, step), {
                size = 40, color = "#44FF44", anchor_x = 0.5, anchor_y = 0.35,
            })
            -- bounce cauldron on each correct input
            holo.tween(cauldron_body, { y = -1.85 }, 0.15, "bounce")
        end)

        g.pattern_matcher:on("match", function(time_elapsed)
            g.turn_success = true
            sm:go("turn_result")
        end)

        g.pattern_matcher:on("fail", function(reason, step, total)
            g.turn_success = false
            g.fail_reason = reason
            sm:go("turn_result")
        end)

        g.pattern_matcher:start()
    end,
    update = function(dt)
        -- pattern_matcher may become nil mid-frame if a callback triggers a state transition
        if not g.pattern_matcher then return end
        if g.play_grace > 0 then
            g.play_grace = g.play_grace - dt
            if g.play_grace <= 0 and not g.play_pattern_shown then
                -- reveal pattern and timer now that input is active
                g.play_pattern_shown = true
                local player = g.turn_mgr:current_player()
                local seq = g.current_sequence
                hud:set(player.side, "pattern", "Pattern: " .. format_pattern(seq), {
                    size = 40, color = "#FFFFFF", anchor_x = 0.5, anchor_y = 0.35,
                })
                hud:set(player.side, "timer", string.format("Time: %.0fs", g.pattern_matcher.time_limit), {
                    size = 28, color = "#AAAAAA", anchor_x = 0.5, anchor_y = 0.2,
                })
            end
            return
        end
        g.pattern_matcher:update(dt)

        if g.pattern_matcher and g.pattern_matcher:is_active() then
            local remaining = g.pattern_matcher.time_limit - g.pattern_matcher._elapsed
            local player = g.turn_mgr:current_player()
            local color = remaining < 3 and "#FF4444" or "#AAAAAA"
            hud:set(player.side, "timer", string.format("Time: %.0fs", math.max(0, remaining)), {
                size = 28, color = color, anchor_x = 0.5, anchor_y = 0.2,
            })
        end
    end,
    exit = function()
        local player = g.turn_mgr:current_player()
        hud:remove(player.side, "pattern")
        hud:remove(player.side, "timer")
        g.pattern_matcher = nil
    end,
}

-- TURN_RESULT: show outcome, apply effects, update meter
states.turn_result = {
    enter = function()
        g.state_timer = 0
        local player = g.turn_mgr:current_player()
        local success = g.turn_success

        -- calculate points
        local base = success and SUCCESS_POINTS or FAIL_POINTS
        if success then
            g.streak:hit()
        else
            g.streak:miss()
        end
        local mult = g.streak:multiplier()

        -- volatile essence doubles fail penalty
        if not success and g.volatile_active then
            mult = mult * 2
            g.volatile_active = false
        end

        local points = math.floor(base * mult)
        g.meter:add(points)
        g.turn_mgr:add_score(player, success and math.abs(points) or 0)

        -- apply card effects
        if success then
            g.current_card.on_success(g)
        else
            g.current_card.on_fail(g)
        end

        -- visual feedback
        if success then
            hud:set(player.side, "result", "SUCCESS! +" .. math.abs(points), {
                size = 56, color = "#44FF44", anchor_x = 0.5, anchor_y = 0.6,
            })
            holo.vfx("explosion", { x = 0, y = -1, z = 0, scale = 1 })
        else
            holo.play_sound("game_yikes")
            local reason_text = g.fail_reason == "timeout" and "TIME'S UP!" or "WRONG!"
            hud:set(player.side, "result", reason_text .. " " .. points, {
                size = 56, color = "#FF4444", anchor_x = 0.5, anchor_y = 0.6,
            })
            -- shake cauldron
            holo.tween(cauldron_body, { x = 0.2 }, 0.1)
            holo.after(0.1, function()
                holo.tween(cauldron_body, { x = -0.2 }, 0.1)
            end)
            holo.after(0.2, function()
                holo.tween(cauldron_body, { x = 0 }, 0.1)
            end)
        end

        local streak_val = g.streak:current()
        if math.abs(streak_val) >= 2 then
            local streak_text = streak_val > 0
                and ("Streak x" .. streak_val .. "!")
                or ("Bad streak x" .. math.abs(streak_val) .. "!")
            hud:set(player.side, "streak", streak_text, {
                size = 28, color = streak_val > 0 and "#88FF88" or "#FF8888",
                anchor_x = 0.5, anchor_y = 0.45,
            })
        end

        update_cauldron_visual()
        update_meter_hud()
    end,
    update = function(dt)
        g.state_timer = g.state_timer + dt
        if g.state_timer >= RESULT_DURATION then
            sm:go("check_end")
        end
    end,
    exit = function()
        local player = g.turn_mgr:current_player()
        hud:remove(player.side, "result")
        hud:remove(player.side, "streak")
    end,
}

-- CHECK_END: check for explosion, win, or continue
states.check_end = {
    enter = function()
        local val = g.meter:get()
        local player = g.turn_mgr:current_player()

        if val <= METER_MIN then
            sm:go("elimination")
            return
        end

        if val >= METER_MAX then
            g.winner = player
            sm:go("game_over")
            return
        end

        -- check extra turn from Second Stir
        if g.extra_turn then
            g.extra_turn = false
            sm:go("turn_intro")
            return
        end

        -- advance to next player
        local next_player = g.turn_mgr:next_turn()
        if next_player then
            sm:go("turn_intro")
        else
            -- last player standing
            local alive = g.turn_mgr:get_alive()
            g.winner = alive[1]
            sm:go("game_over")
        end
    end,
}

-- ELIMINATION: player eliminated, meter resets
states.elimination = {
    enter = function()
        g.state_timer = 0
        local player = g.turn_mgr:current_player()

        -- big explosion
        holo.vfx("explosion", { x = 0, y = -1.5, z = 0, scale = 5 })
        holo.play_sound("game_eliminated")

        hud:set_3d("center", "BOOM!", { y = 3, size = 2, animate = true })

        hud:set(player.side, "eliminated", player.name .. " ELIMINATED!", {
            size = 48, color = "#FF2222", anchor_x = 0.5, anchor_y = 0.5,
        })

        g.turn_mgr:eliminate(player)

        -- reset meter and streak
        g.meter:reset(0)
        g.streak:reset()
        g.volatile_active = false
        g.extra_turn = false
        g.mimic_pattern = nil

        -- shake cauldron violently
        for i = 1, 5 do
            local delay = i * 0.08
            local dx = (i % 2 == 0) and 0.3 or -0.3
            holo.after(delay, function()
                holo.tween(cauldron_body, { x = dx }, 0.08)
            end)
        end
        holo.after(0.5, function()
            holo.tween(cauldron_body, { x = 0 }, 0.2)
        end)
    end,
    update = function(dt)
        g.state_timer = g.state_timer + dt
        if g.state_timer >= ELIM_DURATION then
            local player = g.turn_mgr:current_player()
            hud:remove(player.side, "eliminated")
            hud:clear(player.side)
            clear_center_text()

            -- check if game over
            if g.turn_mgr:alive_count() <= 1 then
                local alive = g.turn_mgr:get_alive()
                g.winner = alive[1]
                sm:go("game_over")
            else
                update_meter_hud()
                local next_player = g.turn_mgr:next_turn()
                if next_player then
                    sm:go("round_start")
                else
                    sm:go("game_over")
                end
            end
        end
    end,
}

-- GAME_OVER: show winner
states.game_over = {
    enter = function()
        g.state_timer = 0
        local name = g.winner and g.winner.name or "Nobody"

        if g.winner then
            holo.play_sound(math.random(2) == 1 and "game_win1" or "game_win2")
        end

        hud:set_3d("center", name .. " WINS!", { y = 3, size = 2, spin = 30 })

        for _, side in ipairs(SIDES) do
            hud:set(side, "winner", name .. " wins!", {
                size = 60, color = "#FFD700", anchor_x = 0.5, anchor_y = 0.5,
            })
            hud:set(side, "restart", "Circle gesture to restart", {
                size = 24, color = "#888888", anchor_x = 0.5, anchor_y = 0.3,
            })
        end

        -- final scores
        for _, p in ipairs(g.turn_mgr.players) do
            local status = p.alive and "Winner" or "Eliminated"
            hud:set(p.side, "final_score", status .. " - Score: " .. p.score, {
                size = 32, color = p.alive and "#FFD700" or "#666666",
                anchor_x = 0.5, anchor_y = 0.2,
            })
        end

        -- victory VFX
        for i = 1, 3 do
            holo.after(i * 0.5, function()
                local angle = (i - 1) * 2.094  -- 120 degrees apart
                holo.vfx("explosion", {
                    x = math.sin(angle) * 1.5,
                    y = -1 + i * 0.3,
                    z = math.cos(angle) * 1.5,
                    scale = 2
                })
            end)
        end
    end,
    update = function(dt)
        g.state_timer = g.state_timer + dt
    end,
}

-- ============================================================
-- Lifecycle
-- ============================================================

function on_start()
    math.randomseed(os.time())
    holo.settings.set("uniform_sides", true)
    holo.settings.set("flip_sides_y", true)

    hud = HUD.new()

    -- initialize game systems
    g.turn_mgr = Turns.new()
    g.meter = Meter.new({ min = METER_MIN, max = METER_MAX, value = 0 })
    g.streak = Streak.new({ base_mult = 1.0, per_hit = 0.25, per_miss = 0.75 })
    g.ingredient_deck = Deck.new(make_ingredients())
    g.ingredient_deck:shuffle()

    -- effect flags
    g.volatile_active = false
    g.extra_turn = false
    g.mimic_pattern = nil
    g.gauges_spawned = false
    g.current_sequence = nil
    g.current_card = nil
    g.pattern_matcher = nil
    g.turn_success = false
    g.fail_reason = nil
    g.winner = nil

    -- register swing events — lobby joins on any swing, gameplay routes to pattern
    local function handle_swing(direction)
        if sm:is("lobby") then
            if g.lobby_on_swing then g.lobby_on_swing(direction) end
            return
        end
        on_any_swing(direction)
    end

    holo.on("swing_up",    function() handle_swing("up") end)
    holo.on("swing_down",  function() handle_swing("down") end)
    holo.on("swing_left",  function() handle_swing("left") end)
    holo.on("swing_right", function() handle_swing("right") end)

    holo.on("button_press", function()
        if sm:is("lobby") and g.lobby_on_button then
            g.lobby_on_button()
        end
    end)

    holo.on("swing_circle", function()
        if elapsed < 1.0 then return end

        if sm:is("lobby") then
            if g.player_count < 2 then return end

            -- add players, assigning each to a side
            for i = 1, g.player_count do
                local side = SIDES[i]
                g.turn_mgr:add_player(SIDE_NAMES[side], { side = side })
            end

            sm:go("intro")
            return
        end

        if sm:is("intro") then
            sm:go("game_begin")
            return
        end

        if sm:is("game_over") then
            -- restart: reload the experience
            holo.load_scene("cauldron_chaos")
            return
        end
    end)

    -- start FSM in lobby
    sm = FSM.new(states, "lobby")

    print("Cauldron Chaos loaded!")
end

function on_update(dt)
    elapsed = elapsed + dt
    sm:update(dt)
    update_cauldron_visual()
end

function on_destroy()
    hud:clear_all()
    print("Cauldron Chaos ended!")
end
