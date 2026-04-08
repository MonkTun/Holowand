-- Chopping minigame for Cauldron Chaos
-- Carrot sits in place; player rapidly moves wand up/down to chop.
-- Each direction reversal (up→down or down→up) = one chop.
-- Faster completion = more bonus points. Timeout = fail.

local Chopping = {}

-- Food definitions: shape, scale, rotation
Chopping.FOODS = {
    carrot = { shape = "Carrot", sx = 4.8, sy = 15.0, sz = 4.8, rz = 90 },
}

local FOOD_Y        =  1
local PIECE_LIFE    =  1.5
local MIN_MAGNITUDE =  0.3

function Chopping.new(opts)
    local game = {
        food_type   = opts.food_type or "carrot",
        num_cuts    = opts.num_cuts or 10,
        time_limit  = opts.time_limit or 10,
        on_complete = opts.on_complete or function() end,
        on_fail     = opts.on_fail or function() end,
        on_score    = opts.on_score or function(bonus) end,
        hud         = opts.hud,
        side        = opts.side or "front",

        cuts_made   = 0,
        active      = false,
        elapsed     = 0,
        food_handle = nil,
        pieces      = {},
        last_dir    = 0,
        gauge_handle = nil,
        -- these are set after spawn from actual bounds
        left_edge   = 0,
        piece_width = 0,
    }

    local food_def = Chopping.FOODS[game.food_type] or Chopping.FOODS.carrot

    -- --------------------------------------------------------
    -- Internal helpers
    -- --------------------------------------------------------

    local function spawn_food()
        local h = holo.spawn(food_def.shape, { x = 0, y = FOOD_Y, z = 0 })
        holo.scale(h, { x = food_def.sx, y = food_def.sy, z = food_def.sz })
        if food_def.rz then
            holo.rotate(h, { x = 0, y = 0, z = food_def.rz })
        end
        game.food_handle = h

        -- get actual world-space bounds to calculate cut positions
        local bounds = holo.get_bounds(h)
        if bounds then
            game.left_edge = bounds.min_x
            local total_length = bounds.size_x
            game.piece_width = total_length / (game.num_cuts + 1)
        end
    end

    local function cleanup_piece(h)
        holo.after(PIECE_LIFE, function()
            holo.destroy(h)
        end)
    end

    local function update_gauge()
        if not game.gauge_handle then return end
        local ratio = math.max(0, 1 - game.elapsed / game.time_limit)
        local color = ratio < 0.3 and "#FF4444" or (ratio < 0.6 and "#FFAA00" or "#44FF44")
        holo.side.set_fill(game.gauge_handle, "fill", ratio)
        holo.side.set_color(game.gauge_handle, "fill", color)
    end

    local function do_chop()
        if not game.food_handle then return end
        if game.piece_width <= 0 then return end

        -- cut position: left_edge + piece_width marching from left to right
        local cut_x = game.left_edge + game.piece_width

        local result = holo.cut(game.food_handle, {
            nx = 1, ny = 0, nz = 0,
            px = cut_x, py = FOOD_Y, pz = 0,
        })
        if not result then return end

        holo.play_sound("whoosh")

        -- the negative piece (left slice) falls away
        holo.add_physics(result.neg, { gravity = true })
        holo.push(result.neg, { x = -0.5, y = 2.5, z = 0 })
        table.insert(game.pieces, result.neg)
        cleanup_piece(result.neg)

        -- the positive piece (right remainder) stays in place
        game.food_handle = result.pos
        game.cuts_made = game.cuts_made + 1

        -- update left_edge: the new piece's left edge is where we just cut
        game.left_edge = cut_x

        -- recalculate piece_width for remaining cuts
        local remaining_cuts = game.num_cuts - game.cuts_made
        if remaining_cuts > 0 then
            local bounds = holo.get_bounds(game.food_handle)
            if bounds then
                game.left_edge = bounds.min_x
                game.piece_width = bounds.size_x / (remaining_cuts + 1)
            end
        end

        update_gauge()

        -- check win
        if game.cuts_made >= game.num_cuts then
            game.active = false
            holo.add_physics(game.food_handle, { gravity = true })
            holo.push(game.food_handle, { x = 0.5, y = 2.0, z = 0 })
            table.insert(game.pieces, game.food_handle)
            cleanup_piece(game.food_handle)
            game.food_handle = nil

            local time_ratio = math.max(0, (game.time_limit - game.elapsed) / game.time_limit)
            local bonus = math.floor(time_ratio * 20)
            game.on_score(bonus)
            game.on_complete()
        end
    end

    -- --------------------------------------------------------
    -- Public API
    -- --------------------------------------------------------

    function game:start()
        self.active = true
        self.elapsed = 0
        self.cuts_made = 0
        self.pieces = {}
        self.last_dir = 0
        spawn_food()

        -- spawn circular gauge for timer
        self.gauge_handle = holo.side.prefab(self.side, "GuageCircle", {
            anchor_x = 0.5, anchor_y = 0.75,
        })
        update_gauge()
    end

    function game:update(dt)
        if not self.active then return end
        self.elapsed = self.elapsed + dt

        local look_y = holo.input.look_y or 0

        if math.abs(look_y) > MIN_MAGNITUDE then
            local cur_dir = look_y > 0 and 1 or -1

            if self.last_dir ~= 0 and cur_dir ~= self.last_dir then
                do_chop()
            end

            self.last_dir = cur_dir
        end

        if self.elapsed >= self.time_limit then
            self.active = false
            self.on_fail("timeout")
            return
        end

        update_gauge()
    end

    function game:cleanup()
        self.active = false
        if self.food_handle then
            holo.destroy(self.food_handle)
            self.food_handle = nil
        end
        for _, h in ipairs(self.pieces) do
            holo.destroy(h)
        end
        self.pieces = {}
        if self.gauge_handle then
            holo.side.remove(self.gauge_handle)
            self.gauge_handle = nil
        end
    end

    return game
end

return Chopping
