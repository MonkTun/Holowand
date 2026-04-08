-- FSM states for Cauldron Chaos
-- Returns a factory: states.new(ctx) -> states table

local Pattern  = require("pattern")
local Patterns = require("patterns")
local Chopping   = require("chopping")
local FruitNinja = require("fruitninja")
local SkullSpin  = require("skullspin")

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
            holo.tween(ctx.cauldron_body, { scale = 6 }, INTRO_DURATION_S, "ease_out")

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
            holo.cancel_tween(ctx.cauldron_body)
            holo.move(ctx.cauldron_body, { x = 0, y = -2, z = 0 })
            holo.scale(ctx.cauldron_body, 6)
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

            vis.show_inactive_sides()

            for _, p in ipairs(g.turn_mgr:get_alive()) do
                hud:set(p.side, "round", "Round " .. round, {
                    size = 60, color = "#FFFFFF", anchor_x = 0.5, anchor_y = 0.5,
                })
            end
        end,
        update = function(dt)
            g.state_timer = g.state_timer + dt
            if g.state_timer >= 2.0 then
                get_sm():go("turn_intro")
            end
        end,
        exit = function()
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

            -- only generate swing pattern for non-minigame cards
            if not g.current_card.minigame then
                if g.mimic_pattern then
                    g.current_sequence = g.mimic_pattern
                    g.mimic_pattern = nil
                else
                    g.current_sequence = Patterns.generate(g.turn_mgr.round, g.streak:current())
                end
            end

            if g.current_card.on_draw then
                g.current_card.on_draw(g)
            end

            hud:set(player.side, "turn_label", player.name .. "'s turn", {
                size = 48, color = "#FFFF00", anchor_x = 0.5, anchor_y = 0.6,
            })
            hud:set(player.side, "card_desc", g.current_card.desc, {
                size = 28, color = "#CCAA66", anchor_x = 0.5, anchor_y = 0.4,
            })

            holo.play_sound("whoosh")

            if g.current_card.vo then
                holo.after(1.5, function()
                    -- duck music so VO is audible
                    holo.set_music("music", { volume = 0.15 })
                    holo.play_sound(g.current_card.vo)
                    holo.after(2.0, function()
                        holo.set_music("music", { volume = 0.5 })
                    end)
                end)
            end
        end,
        update = function(dt)
            g.state_timer = g.state_timer + dt
            if g.state_timer >= INTRO_DURATION then
                if g.current_card.minigame then
                    get_sm():go("turn_minigame")
                else
                    get_sm():go("turn_play")
                end
            end
        end,
        exit = function()
            local player = g.turn_mgr:current_player()
            hud:remove(player.side, "turn_label")
            hud:remove(player.side, "card_desc")
        end,
    }

    -- ============================================================
    -- TURN_PLAY
    -- ============================================================

    -- Direction → rotation for Arrow prefab (arrow points right by default)
    local DIR_ROT = {
        up    = { x = 0, y = 0, z = 0 },
        down  = { x = 0, y = 0, z = 180 },
        left  = { x = 0, y = 0, z = 90 },
        right = { x = 0, y = 0, z = -90 },
    }

    local function spawn_arrow(dir, pos, scale)
        local h = holo.spawn("Arrow", pos)
        holo.scale(h, scale * 2)
        holo.tween(h, { scale = scale }, 0.1, "ease_out")
        local rot = DIR_ROT[dir] or DIR_ROT.right
        holo.rotate(h, rot)
        return h
    end

    states.turn_play = {
        enter = function()
            g.play_grace = 0.5
            g.play_pattern_shown = false
            g.last_pattern_input = -1
            local player = g.turn_mgr:current_player()
            local seq = g.current_sequence
            local time_limit = Patterns.time_limit(seq, g.streak:current())

            -- play voice-over
            holo.play_sound("vo_game_stir")

            -- hide cauldron
            if ctx.cauldron_body then
                holo.cancel_tween(ctx.cauldron_body)
                holo.move(ctx.cauldron_body, { x = 0, y = -100, z = 0 })
            end

            -- arrow handles
            g.stir_arrow = nil      -- main arrow (current direction)
            g.stir_hint = nil       -- small hint arrow (next direction)
            g.stir_gauge = nil      -- timer gauge

            -- spawn timer gauge
            g.stir_gauge = holo.side.prefab(player.side, "GuageCircle", {
                anchor_x = 0.5, anchor_y = 0.85,
            })

            g.pattern_matcher = Pattern.new(seq, { time_limit = time_limit })

            g.pattern_matcher:on("progress", function(step, total, dir)
                holo.play_sound("whoosh")

                -- destroy old arrows
                if g.stir_arrow then holo.destroy(g.stir_arrow) end
                if g.stir_hint then holo.destroy(g.stir_hint) end
                g.stir_arrow = nil
                g.stir_hint = nil

                -- show next direction (if not the last step)
                if step < total then
                    local next_dir = seq[step + 1]
                    g.stir_arrow = spawn_arrow(next_dir, { x = 0, y = 0, z = 0 }, 1.2)
                    -- hint for the one after that
                    if step + 1 < total then
                        local hint_dir = seq[step + 2]
                        g.stir_hint = spawn_arrow(hint_dir, { x = 2.0, y = 0, z = 0 }, 0.2)
                    end
                end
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
                    -- show first arrow + hint
                    local seq = g.current_sequence
                    g.stir_arrow = spawn_arrow(seq[1], { x = 0, y = 0, z = 0 }, 1.2)
                    if #seq > 1 then
                        g.stir_hint = spawn_arrow(seq[2], { x = 2.0, y = 0, z = 0 }, 0.2)
                    end
                end
                return
            end
            g.pattern_matcher:update(dt)

            -- update gauge
            if g.stir_gauge and g.pattern_matcher and g.pattern_matcher:is_active() then
                local ratio = math.max(0, 1 - g.pattern_matcher._elapsed / g.pattern_matcher.time_limit)
                local color = ratio < 0.3 and "#FF4444" or (ratio < 0.6 and "#FFAA00" or "#44FF44")
                holo.side.set_fill(g.stir_gauge, "fill", ratio)
                holo.side.set_color(g.stir_gauge, "fill", color)
            end
        end,
        exit = function()
            -- clean up arrows
            if g.stir_arrow then holo.destroy(g.stir_arrow) end
            if g.stir_hint then holo.destroy(g.stir_hint) end
            g.stir_arrow = nil
            g.stir_hint = nil
            -- clean up gauge
            if g.stir_gauge then
                holo.side.remove(g.stir_gauge)
                g.stir_gauge = nil
            end
            g.pattern_matcher = nil
            -- restore cauldron
            if ctx.cauldron_body then
                holo.move(ctx.cauldron_body, { x = 0, y = -2, z = 0 })
                holo.scale(ctx.cauldron_body, 6)
            end
        end,
    }

    -- ============================================================
    -- TURN_MINIGAME: runs a minigame instead of pattern matching
    -- ============================================================

    states.turn_minigame = {
        enter = function()
            g.play_grace = 0.5
            local player = g.turn_mgr:current_player()
            local card = g.current_card
            local mg_opts = card.minigame_opts or {}

            -- play voice-over for this ingredient
            if mg_opts.vo then
                holo.play_sound(mg_opts.vo)
            end

            -- hide cauldron to reduce visual clutter (cancel any active tweens first)
            if ctx.cauldron_body then
                holo.cancel_tween(ctx.cauldron_body)
                holo.move(ctx.cauldron_body, { x = 0, y = -100, z = 0 })
            end

            g.minigame_bonus = 0

            local minigame_type = card.minigame
            local callbacks = {
                hud         = hud,
                side        = player.side,
                on_complete = function()
                    g.turn_success = true
                    get_sm():go("turn_result")
                end,
                on_fail = function(reason)
                    g.turn_success = false
                    g.fail_reason = reason
                    get_sm():go("turn_result")
                end,
                on_score = function(bonus)
                    g.minigame_bonus = bonus
                end,
            }

            if minigame_type == "fruitninja" then
                callbacks.num_fruits = mg_opts.num_fruits or 8
                g.minigame = FruitNinja.new(callbacks)
            elseif minigame_type == "skullspin" then
                callbacks.streak = g.streak:current()
                g.minigame = SkullSpin.new(callbacks)
            else
                -- default: chopping
                local min_cuts = mg_opts.min_cuts or 7
                local max_cuts = mg_opts.max_cuts or 15
                local num_cuts = math.random(min_cuts, max_cuts)
                local time_limit = 1.5 + num_cuts * 0.2
                callbacks.food_type = mg_opts.food_type or "carrot"
                callbacks.num_cuts = num_cuts
                callbacks.time_limit = time_limit
                g.minigame = Chopping.new(callbacks)
            end

            g.minigame:start()
        end,
        update = function(dt)
            if not g.minigame then return end
            if g.play_grace > 0 then
                g.play_grace = g.play_grace - dt
                return
            end
            g.minigame:update(dt)
        end,
        exit = function()
            if g.minigame then
                g.minigame:cleanup()
                g.minigame = nil
            end
            -- restore cauldron
            if ctx.cauldron_body then
                holo.move(ctx.cauldron_body, { x = 0, y = -2, z = 0 })
                holo.scale(ctx.cauldron_body, 6)
            end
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
            -- add speed bonus from minigame (if any)
            local bonus = g.minigame_bonus or 0
            if success and bonus > 0 then
                points = points + bonus
            end
            g.minigame_bonus = 0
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
                local fail_sound = g.fail_reason == "timeout" and "vo_timer_over" or "game_yikes"
                holo.play_sound(fail_sound)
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
            vis.show_meter()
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
            vis.hide_meter()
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

            if g.winner then
                holo.play_sound(math.random(2) == 1 and "game_win1" or "game_win2")
            end

            -- show WIN or LOST on each player's side
            for _, p in ipairs(g.turn_mgr.players) do
                if p == g.winner then
                    hud:set(p.side, "result", "WIN", {
                        size = 120, color = "#FFD700", anchor_x = 0.5, anchor_y = 0.5,
                    })
                else
                    hud:set(p.side, "result", "LOST", {
                        size = 120, color = "#FF2222", anchor_x = 0.5, anchor_y = 0.5,
                    })
                end
            end

            -- victory explosions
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

        -- Pattern matching (turn_play)
        if sm:is("turn_play") and g.play_grace <= 0 and g.pattern_matcher and g.pattern_matcher:is_active() then
            if ctx.elapsed < (g.last_pattern_input or 0) + SWING_COOLDOWN then return end
            g.last_pattern_input = ctx.elapsed
            g.pattern_matcher:input(direction)
            return
        end

        -- Chopping minigame reads holo.input.look_y directly — no swing routing needed
    end

    return states
end

return M
