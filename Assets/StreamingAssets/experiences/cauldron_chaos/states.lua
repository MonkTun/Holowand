-- FSM states for Cauldron Chaos
-- Returns a factory: states.new(ctx) -> states table

local Pattern = require("pattern")
local Patterns = require("patterns")

local M = {}

-- Constants
local INTRO_DURATION  = 3.0
local RESULT_DURATION = 2.5
local ELIM_DURATION   = 3.0
local SUCCESS_POINTS  = 10
local FAIL_POINTS     = -25
local METER_MIN       = -100
local METER_MAX       = 100
local SWING_COOLDOWN  = 0.4
local LOBBY_SWING_COOLDOWN = 1.0
local INTRO_SPAWN_Y     = -6
local INTRO_SPAWN_SCALE = 6
local INTRO_DURATION_S  = 12

function M.new(ctx)
    local g     = ctx.g
    local hud   = ctx.hud
    local sm    = ctx.sm     -- set after FSM creation
    local vis   = ctx.vis
    local SIDES = ctx.SIDES
    local SIDE_NAMES = ctx.SIDE_NAMES

    -- helper to get sm lazily (it's set after states are created)
    local function get_sm() return ctx.sm end

    local states = {}

    -- ============================================================
    -- LOBBY
    -- ============================================================

    states.lobby = {
        enter = function()
            g.player_count = 2
            g.lobby_last_swing = -1
            g.lobby_wobble_dir = 1

            hud:set_3d("player_count", g.player_count, { y = 0, size = 4 })

            holo.play_music("lobby_music", { loop = true })
            g.lobby_vo_count = 0
            local function play_lobby_vo()
                g.lobby_vo_count = g.lobby_vo_count + 1
                holo.play_sound("vo_player_count")
                holo.after(12.0, function()
                    if not get_sm():is("lobby") then return end
                    if g.lobby_vo_count <= 1 then
                        holo.play_sound("vo_lobby_start")
                    else
                        holo.play_sound("vo_lobby_start2")
                    end
                    holo.after(12.0, function()
                        if not get_sm():is("lobby") then return end
                        play_lobby_vo()
                    end)
                end)
            end
            holo.after(1.5, function()
                if not get_sm():is("lobby") then return end
                play_lobby_vo()
            end)

            g.lobby_on_button = function()
                g.player_count = (g.player_count - 2 + 1) % 3 + 2
                holo.play_sound("whoosh")
                hud:set_3d("player_count", g.player_count, { y = 0, size = 4 })
            end

            g.lobby_on_swing = function(direction)
            end
        end,
        update = function(dt)
            local handle = hud._world and hud._world["player_count"]
            if handle then
                local angle = math.sin(ctx.elapsed * 2) * 20
                holo.rotate(handle, { x = 0, y = angle, z = 0 })
            end
        end,
        exit = function()
            holo.fade_out_all(0.5)
            hud:clear_all()
            vis.clear_center_text()
            hud:remove_3d("player_count")
        end,
    }

    -- ============================================================
    -- INTRO
    -- ============================================================

    states.intro = {
        enter = function()
            g.state_timer = 0

            ctx.cauldron_body = holo.spawn("Cauldron_01", { x = 0, y = INTRO_SPAWN_Y, z = 0 })
            holo.scale(ctx.cauldron_body, INTRO_SPAWN_SCALE)

            holo.tween(ctx.cauldron_body, { y = -2 }, INTRO_DURATION_S, "ease_out")
            holo.tween(ctx.cauldron_body, { scale = 3 }, INTRO_DURATION_S, "ease_out")

            vis.show_inactive_sides()

            holo.play_sound("vo_intro")
        end,
        update = function(dt)
            g.state_timer = g.state_timer + dt
            if g.state_timer >= INTRO_DURATION_S then
                get_sm():go("game_begin")
            end
        end,
        exit = function()
            holo.move(ctx.cauldron_body, { x = 0, y = -2, z = 0 })
            holo.scale(ctx.cauldron_body, 3)
            holo.fade_out_all(0.5)
        end,
    }

    -- ============================================================
    -- GAME_BEGIN
    -- ============================================================

    states.game_begin = {
        enter = function()
            holo.play_music("game_music", { loop = true, volume = 0.5, pitch = 1.0, channel = "music" })
            holo.play_music("boiling",    { loop = true, volume = 0.1, channel = "ambience" })

            g.turn_mgr:next_turn()
            get_sm():go("round_start")
        end,
    }

    -- ============================================================
    -- ROUND_START
    -- ============================================================

    states.round_start = {
        enter = function()
            g.state_timer = 0
            local round = g.turn_mgr.round
            hud:set_3d("center", "Round " .. round, { y = 3, size = 1.5, animate = true })

            if not g.gauges_spawned then
                vis.spawn_gauges()
                g.gauges_spawned = true
            end

            vis.show_inactive_sides()

            for _, p in ipairs(g.turn_mgr:get_alive()) do
                hud:set(p.side, "round", "Round " .. round, {
                    size = 60, color = "#FFFFFF", anchor_x = 0.5, anchor_y = 0.5,
                })
            end
            vis.update_meter_hud()
        end,
        update = function(dt)
            g.state_timer = g.state_timer + dt
            if g.state_timer >= 2.0 then
                get_sm():go("turn_intro")
            end
        end,
        exit = function()
            vis.clear_center_text()
            for _, p in ipairs(g.turn_mgr:get_alive()) do
                hud:remove(p.side, "round")
            end
        end,
    }

    -- ============================================================
    -- TURN_INTRO
    -- ============================================================

    states.turn_intro = {
        enter = function()
            g.state_timer = 0
            local player = g.turn_mgr:current_player()
            holo.side.set(player.side)

            holo.play_sound("game_player_" .. player.index)

            g.current_card = g.ingredient_deck:draw()
            g.ingredient_deck:discard(g.current_card)

            if g.mimic_pattern then
                g.current_sequence = g.mimic_pattern
                g.mimic_pattern = nil
            else
                g.current_sequence = Patterns.generate(g.turn_mgr.round, g.streak:current())
            end

            if g.current_card.on_draw then
                g.current_card.on_draw(g)
            end

            hud:set(player.side, "turn_label", "Your turn, " .. player.name .. "!", {
                size = 44, color = "#FFFF00", anchor_x = 0.5, anchor_y = 0.85,
            })
            hud:set(player.side, "card_name", g.current_card.name, {
                size = 36, color = "#FF8800", anchor_x = 0.5, anchor_y = 0.65,
            })
            hud:set(player.side, "card_desc", g.current_card.desc, {
                size = 24, color = "#CCAA66", anchor_x = 0.5, anchor_y = 0.55,
            })

            for _, p in ipairs(g.turn_mgr:get_alive()) do
                if p ~= player then
                    hud:set(p.side, "watching", player.name .. "'s turn", {
                        size = 36, color = "#888888", anchor_x = 0.5, anchor_y = 0.7,
                    })
                end
            end

            holo.play_sound("whoosh")
            vis.update_meter_hud()
        end,
        update = function(dt)
            g.state_timer = g.state_timer + dt
            if g.state_timer >= INTRO_DURATION then
                get_sm():go("turn_play")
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

    -- ============================================================
    -- TURN_PLAY
    -- ============================================================

    states.turn_play = {
        enter = function()
            g.play_grace = 0.3
            g.play_pattern_shown = false
            g.last_pattern_input = -1
            local player = g.turn_mgr:current_player()
            local seq = g.current_sequence
            local time_limit = Patterns.time_limit(seq, g.streak:current())

            g.pattern_matcher = Pattern.new(seq, { time_limit = time_limit })

            g.pattern_matcher:on("progress", function(step, total, dir)
                holo.play_sound("whoosh")
                hud:set(player.side, "pattern", "Pattern: " .. Patterns.format(seq, step), {
                    size = 40, color = "#44FF44", anchor_x = 0.5, anchor_y = 0.35,
                })
                holo.tween(ctx.cauldron_body, { y = -1.85 }, 0.15, "bounce")
            end)

            g.pattern_matcher:on("match", function(time_elapsed)
                g.turn_success = true
                get_sm():go("turn_result")
            end)

            g.pattern_matcher:on("fail", function(reason, step, total)
                g.turn_success = false
                g.fail_reason = reason
                get_sm():go("turn_result")
            end)

            g.pattern_matcher:start()
        end,
        update = function(dt)
            if not g.pattern_matcher then return end
            if g.play_grace > 0 then
                g.play_grace = g.play_grace - dt
                if g.play_grace <= 0 and not g.play_pattern_shown then
                    g.play_pattern_shown = true
                    local player = g.turn_mgr:current_player()
                    local seq = g.current_sequence
                    hud:set(player.side, "pattern", "Pattern: " .. Patterns.format(seq), {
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

    -- ============================================================
    -- TURN_RESULT
    -- ============================================================

    states.turn_result = {
        enter = function()
            g.state_timer = 0
            local player = g.turn_mgr:current_player()
            local success = g.turn_success

            local base = success and SUCCESS_POINTS or FAIL_POINTS
            if success then
                g.streak:hit()
            else
                g.streak:miss()
            end
            local mult = g.streak:multiplier()

            if not success and g.volatile_active then
                mult = mult * 2
                g.volatile_active = false
            end

            local points = math.floor(base * mult)
            g.meter:add(points)
            g.turn_mgr:add_score(player, success and math.abs(points) or 0)

            if success then
                g.current_card.on_success(g)
            else
                g.current_card.on_fail(g)
            end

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
                holo.tween(ctx.cauldron_body, { x = 0.2 }, 0.1)
                holo.after(0.1, function()
                    holo.tween(ctx.cauldron_body, { x = -0.2 }, 0.1)
                end)
                holo.after(0.2, function()
                    holo.tween(ctx.cauldron_body, { x = 0 }, 0.1)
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

            vis.update_cauldron()
            vis.update_meter_hud()
        end,
        update = function(dt)
            g.state_timer = g.state_timer + dt
            if g.state_timer >= RESULT_DURATION then
                get_sm():go("check_end")
            end
        end,
        exit = function()
            local player = g.turn_mgr:current_player()
            hud:remove(player.side, "result")
            hud:remove(player.side, "streak")
        end,
    }

    -- ============================================================
    -- CHECK_END
    -- ============================================================

    states.check_end = {
        enter = function()
            local val = g.meter:get()
            local player = g.turn_mgr:current_player()

            if val <= METER_MIN then
                get_sm():go("elimination")
                return
            end

            if val >= METER_MAX then
                g.winner = player
                get_sm():go("game_over")
                return
            end

            if g.extra_turn then
                g.extra_turn = false
                get_sm():go("turn_intro")
                return
            end

            local next_player = g.turn_mgr:next_turn()
            if next_player then
                get_sm():go("turn_intro")
            else
                local alive = g.turn_mgr:get_alive()
                g.winner = alive[1]
                get_sm():go("game_over")
            end
        end,
    }

    -- ============================================================
    -- ELIMINATION
    -- ============================================================

    states.elimination = {
        enter = function()
            g.state_timer = 0
            local player = g.turn_mgr:current_player()

            holo.vfx("explosion", { x = 0, y = -1.5, z = 0, scale = 5 })
            holo.play_sound("game_eliminated")

            hud:set_3d("center", "BOOM!", { y = 3, size = 2, animate = true })

            hud:set(player.side, "eliminated", player.name .. " ELIMINATED!", {
                size = 48, color = "#FF2222", anchor_x = 0.5, anchor_y = 0.5,
            })

            g.turn_mgr:eliminate(player)

            g.meter:reset(0)
            g.streak:reset()
            g.volatile_active = false
            g.extra_turn = false
            g.mimic_pattern = nil

            for i = 1, 5 do
                local delay = i * 0.08
                local dx = (i % 2 == 0) and 0.3 or -0.3
                holo.after(delay, function()
                    holo.tween(ctx.cauldron_body, { x = dx }, 0.08)
                end)
            end
            holo.after(0.5, function()
                holo.tween(ctx.cauldron_body, { x = 0 }, 0.2)
            end)
        end,
        update = function(dt)
            g.state_timer = g.state_timer + dt
            if g.state_timer >= ELIM_DURATION then
                local player = g.turn_mgr:current_player()
                hud:remove(player.side, "eliminated")
                hud:clear(player.side)
                vis.clear_center_text()

                if g.turn_mgr:alive_count() <= 1 then
                    local alive = g.turn_mgr:get_alive()
                    g.winner = alive[1]
                    get_sm():go("game_over")
                else
                    vis.update_meter_hud()
                    local next_player = g.turn_mgr:next_turn()
                    if next_player then
                        get_sm():go("round_start")
                    else
                        get_sm():go("game_over")
                    end
                end
            end
        end,
    }

    -- ============================================================
    -- GAME_OVER
    -- ============================================================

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

            for _, p in ipairs(g.turn_mgr.players) do
                local status = p.alive and "Winner" or "Eliminated"
                hud:set(p.side, "final_score", status .. " - Score: " .. p.score, {
                    size = 32, color = p.alive and "#FFD700" or "#666666",
                    anchor_x = 0.5, anchor_y = 0.2,
                })
            end

            for i = 1, 3 do
                holo.after(i * 0.5, function()
                    local angle = (i - 1) * 2.094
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
    -- Swing routing (exposed for main.lua)
    -- ============================================================

    function states.on_any_swing(direction)
        local sm = get_sm()
        if sm:is("lobby") then return end
        if sm:is("turn_play") and g.play_grace <= 0 and g.pattern_matcher and g.pattern_matcher:is_active() then
            if ctx.elapsed < (g.last_pattern_input or 0) + SWING_COOLDOWN then return end
            g.last_pattern_input = ctx.elapsed
            g.pattern_matcher:input(direction)
        end
    end

    return states
end

return M
