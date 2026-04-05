-- Cauldron Chaos: Competitive multiplayer cauldron-brewing party game
-- Players take turns casting spell patterns. Success stabilizes the cauldron,
-- failure destabilizes it. Spell cards add strategic depth. Cauldron at -100
-- eliminates the caster; reaching 100 wins outright.

-- Shared libraries
local FSM     = require("fsm")
local Turns   = require("turns")
local Meter   = require("meter")
local Streak  = require("streak")
local Deck    = require("deck")
local HUD     = require("hud")

-- Experience-local modules
local make_ingredients = require("ingredients")
local Visuals          = require("visuals")
local States           = require("states")

-- ============================================================
-- Constants
-- ============================================================

local SIDES = { "front", "right", "back", "left" }
local SIDE_NAMES = { front = "Player 1", right = "Player 2", back = "Player 3", left = "Player 4" }

local METER_MIN = -100
local METER_MAX = 100

-- ============================================================
-- Game state (single table passed to card effects)
-- ============================================================

local g = {}
local sm
local elapsed = 0

-- Shared context for modules
local ctx = {
    g = g,
    SIDES = SIDES,
    SIDE_NAMES = SIDE_NAMES,
    elapsed = 0,
    cauldron_body = nil,
    hud = nil,
    sm = nil,
    vis = nil,
}

-- ============================================================
-- Lifecycle
-- ============================================================

function on_start()
    math.randomseed(os.time())
    holo.settings.set("uniform_sides", true)
    holo.settings.set("flip_sides_y", false)

    local hud = HUD.new()
    ctx.hud = hud

    -- Initialize game systems
    g.turn_mgr = Turns.new()
    g.meter = Meter.new({ min = METER_MIN, max = METER_MAX, value = 0 })
    g.streak = Streak.new({ base_mult = 1.0, per_hit = 0.25, per_miss = 0.75 })
    g.ingredient_deck = Deck.new(make_ingredients())
    g.ingredient_deck:shuffle()

    -- Effect flags
    g.volatile_active = false
    g.extra_turn = false
    g.mimic_pattern = nil

    g.current_sequence = nil
    g.current_card = nil
    g.pattern_matcher = nil
    g.turn_success = false
    g.fail_reason = nil
    g.winner = nil

    -- Create visuals helper
    local vis = Visuals.new(ctx)
    ctx.vis = vis

    -- Create FSM states (needs ctx.vis, will use ctx.sm lazily)
    local state_defs = States.new(ctx)

    -- Wire up swing events
    local function handle_swing(direction)
        if sm:is("lobby") then
            if g.lobby_on_swing then g.lobby_on_swing(direction) end
            return
        end
        state_defs.on_any_swing(direction)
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
            holo.load_scene("cauldron_chaos")
            return
        end
    end)

    -- Start FSM in lobby
    sm = FSM.new(state_defs, "lobby")
    ctx.sm = sm

    print("Cauldron Chaos loaded!")
end

function on_update(dt)
    elapsed = elapsed + dt
    ctx.elapsed = elapsed
    sm:update(dt)
    if not sm:is("turn_minigame") and not sm:is("turn_play") then
        ctx.vis.update_cauldron()
    end
end

function on_destroy()
    ctx.hud:clear_all()
    print("Cauldron Chaos ended!")
end
