-- skull_demo: API test - audio, 3D text, tween, vfx
local elapsed = 0
local last_swing_time = -1
local swing_cooldown = 0.5
local skull
local rot_x = 0
local rot_y = 0
local swing_count = 0

function on_start()
    print("Skull Demo started!")

    skull = holo.spawn("skull", { x = 0, y = 0, z = 0 })
    holo.tween(skull, { y = 2 }, 2.0, "ease_out")

    local function on_swing(rot_props)
        if elapsed < last_swing_time + swing_cooldown then return end
        last_swing_time = elapsed

        holo.tween(skull, rot_props, 0.5, "bounce")
        holo.play_sound("whoosh")

        swing_count = swing_count + 1

        -- Explode every 5 swings: show VFX + text, then remove text after 2 seconds
        if swing_count % 5 == 0 then
            local pos = holo.get_position(skull)
            holo.vfx("explosion", { x = pos.x, y = pos.y, z = pos.z, scale = 3 })

            -- local txt = holo.ui.text("BOOM " .. swing_count, {
            --     x = pos.x, y = pos.y + 2, z = pos.z,
            --     spin = 45,
            --     size = 0.5,
            --     animate = true
            -- })
            -- holo.after(2.0, function()
            --     holo.ui.remove(txt)
            -- end)
        end
    end

    holo.on("swing_left", function()
        rot_y = rot_y + 90
        on_swing({ rot_y = 90, world = true })
    end)

    holo.on("swing_right", function()
        rot_y = rot_y - 90
        on_swing({ rot_y = -90, world = true })
    end)

    holo.on("swing_up", function()
        rot_x = rot_x - 90
        on_swing({ rot_x = -90, world = true })
    end)

    holo.on("swing_down", function()
        rot_x = rot_x + 90
        on_swing({ rot_x = 90, world = true })
    end)

    -- Circle gesture to go back to menu (with delay so it doesn't trigger immediately)
    holo.on("swing_circle", function()
        if elapsed < 1.0 then return end
        print("Loading hello_world...")
        holo.load_scene("hello_world")
    end)
end

function on_update(dt)
    elapsed = elapsed + dt
end

function on_destroy()
    print("Skull Demo ended!")
end
