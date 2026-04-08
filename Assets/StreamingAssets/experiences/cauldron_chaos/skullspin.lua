-- Skull Spin minigame for Cauldron Chaos
-- Swing wand left and right — the harder you swing, the faster it spins.
-- Reach the target spin speed before time runs out to win.
-- Higher streak = shorter time limit.

local SkullSpin = {}

local SKULL_Y          = 1
local SKULL_SCALE      = 1.5
local TARGET_SPEED     = 3000     -- degrees per second to win
local BASE_TIME        = 5.0      -- base time limit
local TIME_MIN         = 2.0      -- minimum time limit
local FRICTION         = 1.5      -- spin decay per second (exponential)
local ACCEL_GAIN       = 600      -- deg/s added per unit of |look_x| per second
local WHOOSH_THRESHOLD = 0.3      -- min |look_x| to play whoosh sound
local WHOOSH_COOLDOWN  = 0.25     -- seconds between whoosh sounds

function SkullSpin.new(opts)
    local game = {
        on_complete = opts.on_complete or function() end,
        on_fail     = opts.on_fail or function() end,
        on_score    = opts.on_score or function(bonus) end,
        hud         = opts.hud,
        side        = opts.side or "front",
        streak      = opts.streak or 0,

        active       = false,
        elapsed      = 0,
        time_limit   = BASE_TIME,
        spin_speed   = 0,        -- current degrees/sec
        spin_angle   = 0,        -- accumulated rotation
        skull_handle = nil,
        gauge_handle = nil,
        last_whoosh  = -1,
        played_faster = false,
    }

    -- streak shortens time: decay by 0.75 per streak level
    local abs_streak = math.abs(game.streak)
    local decay = math.pow(0.75, abs_streak)
    game.time_limit = math.max(TIME_MIN, TIME_MIN + (BASE_TIME - TIME_MIN) * decay)

    -- --------------------------------------------------------
    -- Internal helpers
    -- --------------------------------------------------------

    local function update_gauge()
        if not game.gauge_handle then return end
        local ratio = math.max(0, 1 - game.elapsed / game.time_limit)
        local color = ratio < 0.3 and "#FF4444" or (ratio < 0.6 and "#FFAA00" or "#44FF44")
        holo.side.set_fill(game.gauge_handle, "fill", ratio)
        holo.side.set_color(game.gauge_handle, "fill", color)
    end

    -- --------------------------------------------------------
    -- Public API
    -- --------------------------------------------------------

    function game:start()
        self.active = true
        self.elapsed = 0
        self.spin_speed = 0
        self.spin_angle = 0
        self.last_whoosh = -1

        self.skull_handle = holo.spawn("Skull", { x = 0, y = SKULL_Y, z = 0 })
        holo.scale(self.skull_handle, SKULL_SCALE)

        self.gauge_handle = holo.side.prefab(self.side, "GuageCircle", {
            anchor_x = 0.5, anchor_y = 0.75,
        })

        holo.play_sound("vo_skull_spin")

        update_gauge()
    end

    function game:update(dt)
        if not self.active then return end
        self.elapsed = self.elapsed + dt

        -- acceleration drives spin: |look_x| directly adds to spin speed
        local look_x = holo.input.look_x or 0
        local magnitude = math.abs(look_x)
        self.spin_speed = self.spin_speed + magnitude * ACCEL_GAIN * dt

        -- whoosh feedback when swinging hard enough
        if magnitude > WHOOSH_THRESHOLD and self.elapsed - self.last_whoosh > WHOOSH_COOLDOWN then
            holo.play_sound("whoosh")
            self.last_whoosh = self.elapsed
        end

        -- apply friction (time-based exponential decay)
        self.spin_speed = self.spin_speed * math.exp(-FRICTION * dt)

        -- rotate skull
        self.spin_angle = self.spin_angle + self.spin_speed * dt
        holo.rotate(self.skull_handle, { x = 0, y = self.spin_angle, z = 0 })

        -- halfway encouragement
        if not self.played_faster and self.spin_speed >= TARGET_SPEED * 0.5 then
            self.played_faster = true
            holo.play_sound("vo_faster")
        end

        -- check win
        if self.spin_speed >= TARGET_SPEED then
            self.active = false
            holo.play_sound("vo_skull_dead")
            holo.vfx("BoneExplosion", { x = 0, y = SKULL_Y, z = 0, scale = 2 })
            -- destroy skull immediately so explosion is visible
            if self.skull_handle then
                holo.destroy(self.skull_handle)
                self.skull_handle = nil
            end
            local time_ratio = math.max(0, (self.time_limit - self.elapsed) / self.time_limit)
            local bonus = math.floor(time_ratio * 20)
            self.on_score(bonus)
            -- delay transition so VFX is visible
            holo.after(1.5, function()
                self.on_complete()
            end)
            return
        end

        -- check timeout
        if self.elapsed >= self.time_limit then
            self.active = false
            self.on_fail("timeout")
            return
        end

        update_gauge()
    end

    function game:cleanup()
        self.active = false
        if self.skull_handle then
            holo.destroy(self.skull_handle)
            self.skull_handle = nil
        end
        if self.gauge_handle then
            holo.side.remove(self.gauge_handle)
            self.gauge_handle = nil
        end
    end

    return game
end

return SkullSpin
