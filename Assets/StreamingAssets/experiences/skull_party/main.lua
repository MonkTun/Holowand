-- skull_party: 4-player hot-potato skull with side switching
local elapsed = 0
local last_swing_time = -1
local swing_cooldown = 0.5
local skull
local swing_count = 0

local sides = { "front", "right", "back", "left" }
local side_index = 1
local side_labels = {}  -- handles for the side indicator texts

local function current_side()
    return sides[side_index]
end

local function show_side_ui()
    -- clear previous labels
    for _, h in ipairs(side_labels) do
        holo.side.remove(h)
    end
    side_labels = {}

    local active = current_side()
    for _, s in ipairs(sides) do
        local is_active = (s == active)
        local label = string.upper(s)
        if is_active then
            label = ">> " .. label .. " <<"
        end
        local h = holo.side.text(s, label, {
            size = is_active and 60 or 36,
            color = is_active and "#FFFF00" or "#FFFFFF40",
            duration = 2.5
        })
        table.insert(side_labels, h)
    end
end

local function switch_to_next_player()
    side_index = (side_index % #sides) + 1
    holo.side.set(current_side())
    show_side_ui()
end

function on_start()
    holo.settings.set("uniform_sides", true)
    print("Skull Party started!")

    skull = holo.spawn("skull", { x = 0, y = 0, z = 0 })
    holo.tween(skull, { y = 2 }, 2.0, "ease_out")

    -- start on front
    holo.side.set("front")
    show_side_ui()

    local function on_swing(rot_props)
        if elapsed < last_swing_time + swing_cooldown then return end
        last_swing_time = elapsed

        holo.tween(skull, rot_props, 0.5, "bounce")
        holo.play_sound("whoosh")

        swing_count = swing_count + 1

        if swing_count % 5 == 0 then
            local pos = holo.get_position(skull)
            holo.vfx("explosion", { x = pos.x, y = pos.y, z = pos.z, scale = 3 })

            -- local boom_txt = holo.side.text(current_side(), "BOOM!", {
            --     size = 72,
            --     color = "#FF4400",
            --     duration = 1.5
            -- })

            -- switch player after a short delay so the explosion is visible
            holo.after(0.8, function()
                switch_to_next_player()
            end)
        end
    end

    holo.on("swing_left", function()
        local r = holo.side.swing_left_rot
        on_swing({ rot_x = r.rot_x, rot_y = r.rot_y, rot_z = r.rot_z, world = true })
    end)

    holo.on("swing_right", function()
        local r = holo.side.swing_right_rot
        on_swing({ rot_x = r.rot_x, rot_y = r.rot_y, rot_z = r.rot_z, world = true })
    end)

    holo.on("swing_up", function()
        local r = holo.side.swing_up_rot
        on_swing({ rot_x = r.rot_x, rot_y = r.rot_y, rot_z = r.rot_z, world = true })
    end)

    holo.on("swing_down", function()
        local r = holo.side.swing_down_rot
        on_swing({ rot_x = r.rot_x, rot_y = r.rot_y, rot_z = r.rot_z, world = true })
    end)

    holo.on("swing_circle", function()
        if elapsed < 1.0 then return end
        holo.load_scene("hello_world")
    end)
end

function on_update(dt)
    elapsed = elapsed + dt
end

function on_destroy()
    for _, h in ipairs(side_labels) do
        holo.side.remove(h)
    end
    print("Skull Party ended!")
end
