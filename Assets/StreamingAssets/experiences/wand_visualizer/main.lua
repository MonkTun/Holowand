-- wand_visualizer: real-time 3D visualization of wand orientation and facing

local wand_body
local wand_tip
local wand_handle

function on_start()
    holo.wand.calibrate()

    wand_body = holo.spawn("cube", { x = 0, y = 2, z = 5 })
    holo.scale(wand_body, { x = 0.3, y = 0.3, z = 1.5 })

    wand_tip = holo.spawn("sphere", { x = 0, y = 2, z = 5.9 })
    holo.scale(wand_tip, { x = 0.2, y = 0.2, z = 0.2 })

    wand_handle = holo.spawn("sphere", { x = 0, y = 2, z = 4.1 })
    holo.scale(wand_handle, { x = 0.15, y = 0.15, z = 0.15 })
end

function on_update(dt)
    local w = holo.wand
    if not w.connected then return end

    -- Quaternion rotation — no wrapping jumps at ±180°
    local q = { x = w.ori_x, y = w.ori_y, z = w.ori_z, w = w.ori_w }

    holo.rotate_quat(wand_body,   q)
    holo.rotate_quat(wand_tip,    q)
    holo.rotate_quat(wand_handle, q)

    print(string.format("R:%.1f P:%.1f Y:%.1f | Facing:%s | Btn:%s",
        w.roll or 0, w.pitch or 0, w.relative_yaw or 0,
        w.facing or "?", w.button and "ON" or "OFF"))
end

function on_destroy()
    print("Wand Visualizer ended")
end
