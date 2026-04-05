# Holowand UGC Platform Roadmap

Transform Holowand into a UGC platform where all gameplay lives in Lua, making it trivial for humans and AI to create holographic experiences.

## Architecture

```
┌─────────────────────────────────────────────────┐
│                  Lua Scripts                     │
│  (gameplay, rules, interactions, UI logic)       │
├─────────────────────────────────────────────────┤
│              Holowand Lua API                    │
│  (holo.spawn, holo.input, holo.tween, etc.)     │
├─────────────────────────────────────────────────┤
│             C# Bridge Layer                      │
│  (MoonSharp VM + API bindings + sandbox)         │
├─────────────────────────────────────────────────┤
│           Unity Engine Layer                     │
│  (rendering, physics, audio, input, networking)  │
└─────────────────────────────────────────────────┘
```

- **Lua Runtime:** MoonSharp (pure C# Lua 5.2, sandboxed, coroutine support)
- **Security model:** Lua gets integer entity handles, never raw GameObjects
- **Holographic abstraction:** Scripts place objects in world space; the engine handles multi-camera rendering

---

## Phase 0 — Lua Runtime Foundation

**Goal:** Lua scripts can run, receive lifecycle events, and print to console.

- Integrate MoonSharp into the Unity project
- Create a Lua VM manager with sandbox configuration (whitelist safe modules only)
- Implement memory and instruction limits to prevent infinite loops / memory bombs
- Create a `LuaScriptBehaviour` MonoBehaviour that loads a `.lua` file and calls `on_start()`, `on_update(dt)`, `on_destroy()`
- Build a hot-reload system that watches `.lua` files and reloads on change
- Add an in-game debug console showing `print()` output

```lua
-- What a script looks like after Phase 0
function on_start()
    print("Hello from Holowand!")
end

function on_update(dt)
    -- called every frame
end
```

---

## Phase 1 — Core Bridge API

**Goal:** Lua can spawn objects, move them, respond to wand input, and use physics.

### API Design Principles
- Flat, verb-first, minimal boilerplate
- Consistent naming: `holo.verb(target, params)`
- Event-driven where possible (AI-friendly)
- Polling available for update loops

### 1.1 Entity System
```lua
local skull = holo.spawn("skull", { x = 0, y = 1, z = 3 })
holo.move(skull, { x = 0, y = 2, z = 3 })
holo.rotate(skull, { x = 0, y = 90, z = 0 })
holo.scale(skull, 2.0)
holo.destroy(skull)
local pos = holo.get_position(skull)
local all = holo.find_all("enemy")
```

Backed by a `PrefabRegistry` (string name to prefab mapping) and an `EntityManager` (handle to GameObject tracking).

### 1.2 Input Bridge
```lua
-- Event-driven
holo.on("swing_left", function() print("left!") end)
holo.on("swing_right", function() print("right!") end)

-- Polling
if holo.input.swing_left then
    holo.rotate(skull, { y = 90 })
end
```

### 1.3 Physics
```lua
holo.add_physics(skull, { mass = 1.0, gravity = true })
holo.push(skull, { x = 0, y = 10, z = 0 })
holo.on("collision", skull, function(other)
    print("hit " .. holo.get_name(other))
end)
local hit = holo.raycast(origin, direction, max_dist)
```

### 1.4 Timers & Coroutines
```lua
holo.after(2.0, function() holo.destroy(skull) end)
holo.every(1.0, function() holo.spawn("coin", random_pos()) end)
holo.run(function()
    holo.tween(skull, { y = 5 }, 1.0)
    holo.wait(0.5)
    holo.tween(skull, { y = 0 }, 1.0)
end)
```

### C# Folder Structure
```
Assets/Scripts/
├── Core/           -- LuaRuntime, LuaScriptBehaviour, LuaConsole
├── Bridge/         -- HoloAPI, EntityBridge, InputBridge, PhysicsBridge, TimerBridge, TweenBridge
├── Registry/       -- PrefabRegistry, EntityManager
├── Input/          -- InputManager (existing, extended)
└── Managers/       -- GameManager (existing, extended)
```

---

## Phase 2 — Rich Gameplay API

**Goal:** Expand the API surface to cover audio, UI, VFX, 3D text, and tweening.

### Tweening / Animation
```lua
holo.tween(skull, { y = 5, rot_y = 360 }, 2.0, "ease_out_bounce")
```

### Audio
```lua
holo.play_sound("slash")
holo.play_music("theme", { loop = true, volume = 0.5 })
```

### UI / HUD
```lua
local score = holo.ui.text("Score: 0", { x = 0.5, y = 0.95, size = 32 })
holo.ui.update(score, "Score: " .. points)
```

### 3D Text (leveraging existing plugin)
```lua
holo.text3d("GAME OVER", { x = 0, y = 3, z = 5, animate = true })
```

### Particles & VFX
```lua
holo.vfx("explosion", { x = 0, y = 1, z = 3 })
holo.vfx("trail", skull)
```

### Scene & State
```lua
holo.set_state("score", 0)
holo.set_state("score", holo.get_state("score") + 1)
holo.load_scene("level2")
```

---

## Phase 3 — Content Authoring Pipeline

**Goal:** Define a standard format for experiences so they can be loaded, browsed, and shared.

### Experience Format
```
experiences/
├── wand_tennis/
│   ├── manifest.json        -- metadata, thumbnail, author
│   ├── main.lua             -- entry point
│   ├── enemy.lua            -- modular scripts
│   └── preview.png
```

### Prefab Catalogue
A curated, growing set of prefabs scripts can reference by name:
- **Primitives:** cube, sphere, cylinder, plane
- **Characters:** skull, skeleton, ghost, wizard
- **Props:** coin, gem, chest, door, wall, platform
- **FX:** explosion, sparkle, smoke, trail
- **Environment:** tree, rock, water, torch

### Experience Browser
- Grid UI of available experiences with thumbnails
- Load/unload experiences at runtime
- Each experience runs in its own isolated Lua sandbox

### Hot-Reload Workflow
Creators use VS Code externally + hot-reload. No in-app editor needed yet.

---

## Phase 4 — Safety & Sandboxing

**Goal:** Make UGC safe to run.

| Threat | Mitigation |
|--------|-----------|
| Infinite loops | MoonSharp instruction counter — kill after N ops |
| Memory bombs | Cap table/string allocations |
| File system access | Sandbox removes `io`, `os`, `loadfile`, `dofile` |
| Entity spam | Max entities per script (e.g., 200) |
| CPU hog | Per-script time budget per frame (e.g., 2ms) |
| Cross-script attacks | Each experience gets its own `Script` instance |

---

## Phase 5 — AI Script Generation

**Goal:** Make it trivial for LLMs to generate working Holowand experiences.

### Compact API Reference (for LLM context)
```
holo.spawn(prefab, {x,y,z}) → id
holo.destroy(id)
holo.move(id, {x,y,z})
holo.rotate(id, {x,y,z})
holo.scale(id, factor)
holo.tween(id, props, dur, easing?)
holo.on(event, callback)
holo.on(event, id, callback)
holo.after(sec, callback)
holo.every(sec, callback)
holo.play_sound(name)
holo.ui.text(str, {x,y,size}) → id
holo.text3d(str, {x,y,z})
holo.vfx(name, pos_or_id)
holo.add_physics(id, {mass, gravity})
holo.push(id, {x,y,z})
holo.raycast(origin, dir, dist) → hit?
holo.get_position(id) → {x,y,z}
holo.set_state(key, val) / holo.get_state(key)
holo.load_scene(name) / holo.list_scenes() → [{id,name,description,author}]
holo.play_sound(name) / holo.play_music(name, {loop,volume}) / holo.stop_music()
holo.ui.text(str, {x,y,z,face,spin,size,animate}) → handle
holo.ui.update(handle, str) / holo.ui.remove(handle)
holo.vfx(name, {x,y,z,scale}) or holo.vfx(name, entityHandle)

Events: swing_left, swing_right, swing_up, swing_down, swing_circle, collision
Prefabs: cube, sphere, cylinder, plane, capsule, quad, skull, coin, gem, ...
Easing: linear, ease_in, ease_out, ease_in_out, bounce, elastic
```

This ~20-line reference is enough for any LLM to generate correct scripts.

### AI Prompt Template
```
You are generating a Holowand experience script.
The player uses a wand with 4 swing directions.
The display is a holographic 3D environment.
Available API: [API reference]
User request: "Make a game where I swing to hit flying skulls"
```

### Future: In-App AI Generation
- Text box: "Describe your experience"
- Calls Claude API with API reference as context
- Generates and loads `main.lua` immediately
- User tweaks and iterates

---

## Phase 6 — Platform & Sharing

**Goal:** Cloud-based experience sharing and community.

- Cloud backend for uploading/downloading experiences (Firebase, Supabase, or custom)
- User accounts, profiles, favorites
- Rating system: play count, likes, featured
- Experience versioning
- Analytics on popularity and engagement
- Multiplayer support (shared Lua state via Netcode for GameObjects)

---

## Example: What a Complete Experience Looks Like

```lua
-- skull_smash.lua: Swing to hit skulls, earn points
local score = 0
local score_text = holo.ui.text("Score: 0", { x = 0.5, y = 0.9, size = 48 })

holo.every(2.0, function()
    local skull = holo.spawn("skull", {
        x = math.random(-3, 3),
        y = math.random(1, 4),
        z = 5
    })
    holo.tween(skull, { z = -1 }, 4.0, "linear")
    holo.after(4.0, function() holo.destroy(skull) end)
end)

holo.on("swing_left", function()
    local hit = holo.raycast({ x = 0, y = 1.5, z = 0 }, { x = -1, y = 0, z = 1 }, 10)
    if hit then
        holo.vfx("explosion", hit.entity)
        holo.destroy(hit.entity)
        holo.play_sound("smash")
        score = score + 1
        holo.ui.update(score_text, "Score: " .. score)
    end
end)
```

---

## Key Design Decisions

1. **Holographic-first abstraction:** Scripts place objects in world space. The engine handles 4-camera rendering. No camera control exposed to Lua.
2. **Fixed prefab catalogue first.** User-uploaded 3D models are Phase 6+ (requires GLB loading, content moderation).
3. **Local filesystem first.** Experiences live in `StreamingAssets/experiences/`. Cloud comes in Phase 6.
4. **No in-app editor early.** VS Code + hot-reload is the creator workflow. In-app editor is a polish item.

---

## Changelog

### 2026-04-04
- **MoonSharp integrated** — added source-only (removed precompiled DLLs that caused ambiguous type errors)
- **InputManager: dominant-axis swing detection** — only the strongest axis (X or Y) fires a swing direction, preventing diagonal false triggers. Threshold exposed as `swingThreshold` in Inspector (default 2.0)
- **Experience folder structure created** — `StreamingAssets/experiences/skull_demo/main.lua` exists as first test experience
- **Phase 2: StateBridge** — `holo.set_state(key, val)` / `holo.get_state(key)` for per-experience key-value state
- **Phase 2: AudioBridge** — `holo.play_sound(name)`, `holo.play_music(name, {loop, volume})`, `holo.stop_music()`. Loads clips from `Resources/Audio/`, case-insensitive lookup
- **Phase 2: UIBridge (3D Text)** — `holo.ui.text(str, {x, y, z, face, spin, size, animate})` → handle, `holo.ui.update(handle, str)`, `holo.ui.remove(handle)`. Uses 3DTextGenerator plugin for holographic 3D text in world space with optional spinning rotation. Requires template OrderableText in scene with character prefabs assigned
- **Phase 2: VFXBridge** — `holo.vfx(name, {x, y, z, scale})` or `holo.vfx(name, entityHandle)`. Loads particle prefabs from `Resources/VFX/`, case-insensitive lookup. Supports `scale` parameter. Auto-destroys when particles finish
- **Phase 2: SceneBridge** — `holo.load_scene(name)` loads a different experience (`experiences/{name}/main.lua`), tearing down the current one. Deferred to next frame so the Lua call stack can finish
- **3DTextGenerator: centered pivot** — text block is now centered at parent origin (offset by half width/height). Individual letters no longer rotate independently; parent transform handles rotation for the whole block
- **TextSpinner component** — simple Y-axis continuous rotation for holographic text visibility from all angles
- **Phase 2 complete** — all Rich Gameplay API features implemented (audio, 3D text UI, VFX, state, scene loading)
- **skull_demo updated** — showcases all Phase 2 APIs: whoosh sound on swing, explosion VFX every 5 swings with temporary "BOOM" 3D text that auto-removes after 2 seconds
- **Phase 3: Experience manifest format** — each experience folder now has a `manifest.json` with name, description, author, version, entry point
- **Phase 3: ExperienceLoader** — scans `StreamingAssets/experiences/` on startup, parses all manifests, exposes `Experiences` list and `GetManifest(id)` lookup
- **Phase 3: SceneBridge expanded** — `holo.list_scenes()` returns table of available experiences `[{id, name, description, author}]`. `holo.load_scene(name)` now reads manifest entry point
- **Phase 3: Primitive prefabs** — PrefabRegistry auto-registers Unity primitives at startup: `cube`, `sphere`, `cylinder`, `plane`, `capsule`, `quad`. Lua can now `holo.spawn("cube", {x,y,z})`
- **InputManager: circle gesture** — `swing_circle` event fires when all 4 swing directions (up/down/left/right) are detected within a 2-second window. Exposed as `holo.on("swing_circle", fn)` and `holo.input.swing_circle`. Time window tunable via Inspector (`circleTimeWindow`)
- **Experience switching demo** — hello_world spawns primitives + 3D text, swing right loads skull_demo. skull_demo circle gesture loads back to hello_world. Both have 1-second input delay to prevent accidental instant re-triggers on scene switch

---

## Implementation Priority (Quick Wins)

| # | Task | Phase | Why |
|---|------|-------|-----|
| 1 | MoonSharp integration + LuaRuntime | 0 | Everything depends on this |
| 2 | EntityBridge (spawn/move/rotate/destroy) | 1 | Visible results immediately |
| 3 | InputBridge (swing events) | 1 | Makes it interactive |
| 4 | TweenBridge | 1 | Makes it feel polished |
| 5 | Hot-reload | 0 | 10x iteration speed |
| 6 | Prefab registry + 5 basic prefabs | 1 | Content variety |
| 7 | TimerBridge | 1 | Enables game loops |
| 8 | AI API reference doc | 5 | Enables AI generation |
