-- Spell ingredient card templates for Cauldron Chaos

local function make_ingredients()
    local ingredients = {}
    -- 3 copies of each to fill the deck
    local templates = {
        {
            name = "Volatile Essence",
            desc = "Next fail = double penalty",
            on_success = function(g) end,
            on_fail = function(g) end,
            on_draw = function(g)
                g.volatile_active = true
            end,
        },
        {
            name = "Second Stir",
            desc = "Success = extra turn",
            on_success = function(g)
                g.extra_turn = true
            end,
            on_fail = function(g) end,
        },
        {
            name = "Pungent Fumes",
            desc = "Success = skip next player",
            on_success = function(g)
                g.turn_mgr:skip()
            end,
            on_fail = function(g) end,
        },
        {
            name = "Cursed Root",
            desc = "Success = reverse turn order",
            on_success = function(g)
                g.turn_mgr:reverse()
            end,
            on_fail = function(g) end,
        },
        {
            name = "Stabilizing Salt",
            desc = "Success = reduce streak pressure",
            on_success = function(g)
                g.streak:reduce(2)
            end,
            on_fail = function(g) end,
        },
        {
            name = "Mimic Hex",
            desc = "Next player repeats your pattern",
            on_success = function(g)
                g.mimic_pattern = g.current_sequence
            end,
            on_fail = function(g)
                g.mimic_pattern = g.current_sequence
            end,
        },
    }
    for _, t in ipairs(templates) do
        for i = 1, 3 do
            local card = {}
            for k, v in pairs(t) do card[k] = v end
            table.insert(ingredients, card)
        end
    end
    return ingredients
end

return make_ingredients
