-- Visual helpers for Cauldron Chaos
-- Returns a factory: visuals.new(game_context) -> vis object

local M = {}

function M.new(ctx)
    local vis = {}
    local gauge_handles = {}

    function vis.update_cauldron()
        if not ctx.cauldron_body then return end
        local val = ctx.g.meter:get()
        local abs_val = math.abs(val)

        if val < -50 then
            local pulse = 6.0 + math.sin(ctx.elapsed * 8) * 0.3
            holo.scale(ctx.cauldron_body, pulse)
        else
            holo.scale(ctx.cauldron_body, 6.0)
        end

        local tension = math.max(0, (abs_val - 33) / 67)
        holo.set_music("music",    { pitch = 1.0 + tension * 0.5 })
        holo.set_music("ambience", { volume = 0.1 + tension * 0.9 })
    end

    -- Show stability gauge on all alive players' screens (call on turn_result enter)
    function vis.show_meter()
        local ratio = ctx.g.meter:ratio()
        local val = ctx.g.meter:get()
        local color = val < -50 and "#FF4444" or (val > 50 and "#44FF44" or "#FFAA00")

        for _, p in ipairs(ctx.g.turn_mgr:get_alive()) do
            gauge_handles[p.side] = holo.side.prefab(p.side, "Guage", {
                anchor_x = 0.5, anchor_y = 0.5,
            })
            holo.side.set_fill(gauge_handles[p.side], "fill", ratio)
            holo.side.set_color(gauge_handles[p.side], "fill", color)
        end

        -- play VO when potion is getting unstable or almost ready
        if val < -33 then
            holo.play_sound("vo_potion_unstable")
        elseif val > 33 then
            holo.play_sound("vo_potion_ready")
        end
    end

    -- Remove the meter gauges (call on turn_result exit)
    function vis.hide_meter()
        for side, handle in pairs(gauge_handles) do
            holo.side.remove(handle)
        end
        gauge_handles = {}
    end

    function vis.show_inactive_sides()
        local active_sides = {}
        for _, p in ipairs(ctx.g.turn_mgr.players) do
            if p.alive then active_sides[p.side] = true end
        end
        for _, side in ipairs(ctx.SIDES) do
            if not active_sides[side] then
                ctx.hud:set(side, "inactive", "X", {
                    size = 120, color = "#FF0000", anchor_x = 0.5, anchor_y = 0.5,
                })
            end
        end
    end

    function vis.clear_inactive_sides()
        for _, side in ipairs(ctx.SIDES) do
            ctx.hud:remove(side, "inactive")
        end
    end

    function vis.clear_center_text()
        ctx.hud:remove_3d("center")
    end

    return vis
end

return M
