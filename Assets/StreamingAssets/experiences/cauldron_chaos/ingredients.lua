-- Spell ingredient card templates for Cauldron Chaos

local function make_ingredients()
    local ingredients = {}
    -- 3 copies of each to fill the deck
    local templates = {
        {
            name = "Volatile Essence",
            desc = "Next fail = double penalty",
            vo = "vo_game_penalty",
            on_success = function(g) end,
            on_fail = function(g) end,
            on_draw = function(g)
                g.volatile_active = true
            end,
        },
        {
            name = "Second Stir",
            desc = "Success = extra turn",
            vo = "vo_game_extra",
            on_success = function(g)
                g.extra_turn = true
            end,
            on_fail = function(g) end,
        },
        {
            name = "Pungent Fumes",
            desc = "Success = skip next player",
            vo = "vo_game_skip",
            on_success = function(g)
                g.turn_mgr:skip()
            end,
            on_fail = function(g) end,
        },
        {
            name = "Cursed Root",
            desc = "Success = reverse turn order",
            vo = "vo_game_reverse",
            on_success = function(g)
                g.turn_mgr:reverse()
            end,
            on_fail = function(g) end,
        },
        -- {
        --     name = "Stabilizing Salt",
        --     desc = "Success = reduce streak pressure",
        --     on_success = function(g)
        --         g.streak:reduce(2)
        --     end,
        --     on_fail = function(g) end,
        -- },
        -- {
        --     name = "Mimic Hex",
        --     desc = "Next player repeats your pattern",
        --     on_success = function(g)
        --         g.mimic_pattern = g.current_sequence
        --     end,
        --     on_fail = function(g)
        --         g.mimic_pattern = g.current_sequence
        --     end,
        -- },
        -- Chopping minigame (disabled for testing)
        {
            name = "Carrot",
            desc = "Chop the carrot!",
            copies = 6,
            minigame = "chopping",
            minigame_opts = { food_type = "carrot", min_cuts = 7, max_cuts = 15, vo = "vo_game_carrot" },
            on_success = function(g) end,
            on_fail = function(g) end,
        },
        -- Skull spin minigame (disabled for testing)
        {
            name = "Skull Spin",
            desc = "Spin the skull!",
            copies = 5,
            minigame = "skullspin",
            minigame_opts = { vo = "vo_skull_spin" },
            on_success = function(g) end,
            on_fail = function(g) end,
        },
        -- Fruit ninja minigame
        -- {
        --     name = "Fruit Ninja",
        --     desc = "Slice the fruits!",
        --     copies = 6,
        --     minigame = "fruitninja",
        --     minigame_opts = { num_fruits = 8, vo = "vo_game_fruitninja" },
        --     on_success = function(g) end,
        --     on_fail = function(g) end,
        -- },
    }
    for _, t in ipairs(templates) do
        local copies = t.copies or 3
        for i = 1, copies do
            local card = {}
            for k, v in pairs(t) do card[k] = v end
            card.copies = nil
            table.insert(ingredients, card)
        end
    end
    return ingredients
end

return make_ingredients
