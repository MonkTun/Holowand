-- hello_world: tests experience listing, primitives, and scene switching
local elapsed = 0
local input_delay = 1.0

function on_start()
    print("Hello World started!")

    -- List all available experiences
    local scenes = holo.list_scenes()
    for i, scene in ipairs(scenes) do
        print(i .. ": " .. scene.name .. " (" .. scene.id .. ") - " .. scene.description)
    end

    -- Spawn some primitives to prove they work
    local cube = holo.spawn("cube", { x = -2, y = 2, z = 0 })
    local sphere = holo.spawn("sphere", { x = 0, y = 2, z = 0 })
    local cylinder = holo.spawn("cylinder", { x = 2, y = 2, z = 0 })

    -- Show 3D text
    holo.ui.text("SWING TO SWITCH", {
        x = 0, y = 4, z = 0,
        spin = 20,
        size = 0.4
    })

    -- Swing right to load skull_demo (after delay)
    holo.on("swing_right", function()
        if elapsed < input_delay then return end
        print("Loading skull_demo...")
        holo.load_scene("skull_demo")
    end)
end

function on_update(dt)
    elapsed = elapsed + dt
end

function on_destroy()
    print("Hello World ended!")
end
