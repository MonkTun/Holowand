-- Fruit Ninja minigame for Cauldron Chaos
-- Fruits and skulls launch upward. Chop fruits, avoid skulls.
-- You always chop the highest item — so time your swings to dodge skulls.
-- Not time-based: succeed by cutting all fruits, fail by chopping a skull.

local FruitNinja = {}

local LAUNCH_X_MIN   = -2.0
local LAUNCH_X_MAX   =  2.0
local LAUNCH_Y       = -5
local FALL_Y         = -6       -- below this = missed
local LAUNCH_VY_MIN  =  9.0
local LAUNCH_VY_MAX  = 12.0
local GRAVITY         = -8.0
local FRUIT_SCALE    =  1.5
local FRUIT_SCALE_SM =  0.6     -- small when outside cut zone
local SKULL_SCALE    =  1.2
local SKULL_SCALE_SM =  0.5
local PIECE_LIFE     =  1.5
local MIN_MAGNITUDE  =  0.3
local SPAWN_INTERVAL =  0.6     -- seconds between launches
local SKULL_CHANCE   =  0.25    -- 25% chance each spawn is a skull
local MAX_MISSES     =  3       -- miss this many fruits = fail

function FruitNinja.new(opts)
    local game = {
        num_fruits    = opts.num_fruits or 8,
        on_complete   = opts.on_complete or function() end,
        on_fail       = opts.on_fail or function() end,
        on_score      = opts.on_score or function(bonus) end,
        hud           = opts.hud,
        side          = opts.side or "front",

        fruits_cut    = 0,
        fruits_missed = 0,
        fruits_spawned = 0,
        active        = false,
        elapsed       = 0,
        spawn_timer   = 0,
        pieces        = {},
        last_dir      = 0,
        gauge_handle  = nil,

        -- items in the air: { handle, x, y, vy, is_skull }
        items         = {},
    }

    -- --------------------------------------------------------
    -- Internal helpers
    -- --------------------------------------------------------

    local function random_x()
        return LAUNCH_X_MIN + math.random() * (LAUNCH_X_MAX - LAUNCH_X_MIN)
    end

    local function random_vy()
        return LAUNCH_VY_MIN + math.random() * (LAUNCH_VY_MAX - LAUNCH_VY_MIN)
    end

    local function launch_item(is_skull)
        local shape = is_skull and "Skull" or "Pumpkin_01"
        local scale = is_skull and SKULL_SCALE or FRUIT_SCALE
        local x = random_x()

        local h = holo.spawn(shape, { x = x, y = LAUNCH_Y, z = 0 })
        holo.scale(h, scale)

        local item = {
            handle = h,
            x = x,
            y = LAUNCH_Y,
            vy = random_vy(),
            is_skull = is_skull,
        }
        table.insert(game.items, item)

        if not is_skull then
            game.fruits_spawned = game.fruits_spawned + 1
        end
    end

    local function cleanup_piece(h)
        holo.after(PIECE_LIFE, function()
            holo.destroy(h)
        end)
    end

    local function update_gauge()
        if not game.gauge_handle then return end
        -- show progress: fruits cut / total needed
        local ratio = game.fruits_cut / game.num_fruits
        local color = ratio < 0.3 and "#FF4444" or (ratio < 0.7 and "#FFAA00" or "#44FF44")
        holo.side.set_fill(game.gauge_handle, "fill", ratio)
        holo.side.set_color(game.gauge_handle, "fill", color)
    end

    local function find_highest_item()
        local highest = nil
        for _, item in ipairs(game.items) do
            if not highest or item.y > highest.y then
                highest = item
            end
        end
        return highest
    end

    local function remove_item(target)
        for i, item in ipairs(game.items) do
            if item == target then
                table.remove(game.items, i)
                return
            end
        end
    end

    local function do_slice()
        local target = find_highest_item()
        if not target then return end

        -- cut it
        local result = holo.cut(target.handle, { nx = 0, ny = 1, nz = 0 })
        if not result then
            -- cut failed (maybe mesh issue), just destroy it
            holo.destroy(target.handle)
            remove_item(target)
            return
        end

        holo.play_sound("whoosh")

        -- both halves fly apart
        holo.add_physics(result.pos, { gravity = true })
        holo.push(result.pos, { x = 1.5, y = 2.0, z = 0 })
        table.insert(game.pieces, result.pos)
        cleanup_piece(result.pos)

        holo.add_physics(result.neg, { gravity = true })
        holo.push(result.neg, { x = -1.5, y = 2.0, z = 0 })
        table.insert(game.pieces, result.neg)
        cleanup_piece(result.neg)

        remove_item(target)

        if target.is_skull then
            -- chopped a skull — instant fail
            game.active = false
            holo.play_sound("game_yikes")
            game.on_fail("skull")
            return
        end

        game.fruits_cut = game.fruits_cut + 1
        update_gauge()

        -- check win
        if game.fruits_cut >= game.num_fruits then
            game.active = false
            game.on_score(math.max(0, 10 - game.fruits_missed * 3))
            game.on_complete()
        end
    end

    -- --------------------------------------------------------
    -- Public API
    -- --------------------------------------------------------

    function game:start()
        self.active = true
        self.elapsed = 0
        self.spawn_timer = 0
        self.fruits_cut = 0
        self.fruits_missed = 0
        self.fruits_spawned = 0
        self.pieces = {}
        self.items = {}
        self.last_dir = 0

        self.gauge_handle = holo.side.prefab(self.side, "GuageCircle", {
            anchor_x = 0.5, anchor_y = 0.85,
        })

        -- launch first fruit immediately
        launch_item(false)
        update_gauge()
    end

    function game:update(dt)
        if not self.active then return end
        self.elapsed = self.elapsed + dt
        self.spawn_timer = self.spawn_timer + dt

        -- spawn new items at intervals
        if self.spawn_timer >= SPAWN_INTERVAL then
            self.spawn_timer = self.spawn_timer - SPAWN_INTERVAL

            -- still need to spawn more fruits?
            local fruits_remaining = self.num_fruits - self.fruits_spawned
            if fruits_remaining > 0 then
                -- chance of skull (but not if very few fruits left — be fair)
                local is_skull = fruits_remaining > 2 and math.random() < SKULL_CHANCE
                launch_item(is_skull)
            end
        end

        -- update physics for all items
        for i = #self.items, 1, -1 do
            local item = self.items[i]
            item.vy = item.vy + GRAVITY * dt
            item.y = item.y + item.vy * dt
            holo.move(item.handle, { x = item.x, y = item.y, z = 0 })

            -- fell below screen
            if item.y < FALL_Y then
                holo.destroy(item.handle)
                if not item.is_skull then
                    self.fruits_missed = self.fruits_missed + 1
                end
                table.remove(self.items, i)

                -- too many misses
                if self.fruits_missed >= MAX_MISSES then
                    self.active = false
                    self.on_fail("missed")
                    return
                end
            end
        end

        -- scale: highest item is big (in cut zone), others are small
        local highest = find_highest_item()
        for _, item in ipairs(self.items) do
            if item == highest then
                local s = item.is_skull and SKULL_SCALE or FRUIT_SCALE
                holo.scale(item.handle, s)
            else
                local s = item.is_skull and SKULL_SCALE_SM or FRUIT_SCALE_SM
                holo.scale(item.handle, s)
            end
        end

        -- detect direction reversals for slicing
        local look_y = holo.input.look_y or 0
        if math.abs(look_y) > MIN_MAGNITUDE then
            local cur_dir = look_y > 0 and 1 or -1
            if self.last_dir ~= 0 and cur_dir ~= self.last_dir then
                do_slice()
            end
            self.last_dir = cur_dir
        end

        -- all fruits spawned and none left in air = done (shouldn't normally happen)
        if self.fruits_spawned >= self.num_fruits and #self.items == 0 and self.active then
            if self.fruits_cut >= self.num_fruits then
                self.active = false
                self.on_score(math.max(0, 10 - self.fruits_missed * 3))
                self.on_complete()
            else
                self.active = false
                self.on_fail("missed")
            end
        end

        update_gauge()
    end

    function game:cleanup()
        self.active = false
        for _, item in ipairs(self.items) do
            holo.destroy(item.handle)
        end
        self.items = {}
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

return FruitNinja
