# Holowand

Lua-driven UGC platform for holographic AR experiences, built in Unity 6.

## Quick Start

- **Unity version**: 6000.0.51f1
- **Main scene**: `Assets/Scenes/MainScene.unity`
- **Native plugin**: Run `Assets/Plugins/macOS/build_plugin.sh` after modifying `WandBLE.m`

## Architecture

```
Lua Scripts (StreamingAssets/experiences/)
    ↓ holo.* API
C# Bridge Layer (Assets/Scripts/Bridge/)
    ↓
Unity Engine
```

- **MoonSharp** (Lua 5.2 in C#) runs sandboxed scripts with instruction limits
- **Bridge pattern**: Each subsystem (Entity, Physics, Input, Audio, VFX, Wand, Side, etc.) is a static class with a `Register(Script, Table)` method that populates the `holo` table
- **Entity handles**: Lua receives integer handles, never raw GameObjects
- **Script lifecycle**: `on_start()` → `on_update(dt)` → `on_destroy()`

## Project Structure

```
Assets/
  Scripts/
    Bridge/      — Lua API bindings (EntityBridge, WandBridge, etc.)
    Core/        — LuaRuntime, LuaScriptBehaviour, ExperienceLoader
    Input/       — InputManager (swing detection from mouse or wand)
    Wand/        — WandConnection (BLE via native CoreBluetooth plugin)
    Registry/    — EntityManager, PrefabRegistry
    Managers/    — GameManager singleton
  Plugins/
    macOS/       — WandBLE.m/.bundle (native CoreBluetooth plugin)
    moonsharp/   — MoonSharp Lua runtime
  StreamingAssets/
    experiences/ — Lua experiences (manifest.json + main.lua each)
  Resources/     — Audio/, VFX/ loaded by bridges at runtime
Wand/
  firmware/      — ESP32 Arduino firmware (wand.ino)
  tools/         — Python debug scripts (wand_test.py, wand_inspect.py)
```

## Wand Hardware

- **MCU**: ESP32-C6 with native USB (no CH340/CP2102)
- **IMU**: Yahboom 10-axis module (WT901-compatible), all sensors confirmed: accel, gyro, magnetometer, barometer
- **IMU connection**: UART 9600 baud, GPIO4 (RX) / GPIO5 (TX), 11-byte frames (header 0x55)
- **Button**: GPIO 0, INPUT_PULLUP
- **USB port**: `/dev/cu.usbmodem2101`

### Arduino IDE Settings

- Board: **ESP32C6 Dev Module**
- Partition Scheme: **Default 4MB with spiffs**
- USB CDC On Boot: **Enabled**
- The .ino must be in a matching folder: `wand/wand.ino`

### BLE Protocol (Nordic UART Service)

| Message | Format | Timing |
|---------|--------|--------|
| Button | `BTN=ON\n` / `BTN=OFF\n` | On press/release |
| Rotation | `ROT <x> <y>\n` | While button held, per gyro frame |
| Acceleration | `ACC <x> <y> <z>\n` | While button held, per accel frame |
| Orientation | `ORI <roll*10> <pitch*10> <yaw*10>\n` | Every 100ms, always |
| Mag cal | `MAGCAL=START\n` / `MAGCAL=DONE\n` | Long-press (3s) toggle |

### IMU Data Conversion

- Angle: `raw / 32768.0 * 180.0` → degrees, sent as `lroundf(deg * 10)` (tenths)
- Gyro: `raw / 32768.0 * 2000.0` → DPS, dead zone < 3.0, scaled `* 3.0`
- Accel: `raw / 32768.0 * 16.0` → g-force, sent as `int(g * 100)` (hundredths of g)
- Unity divides by 10 to recover degrees; negates roll and yaw for coordinate system match

### Magnetometer Calibration

Long-press button (3+ seconds) to toggle: first starts cal, second ends and saves. During cal, rotate wand in figure-8. Uses IMU register 0x01 (CALSW) via UART write protocol.

### Native Plugin

- Source: `Assets/Plugins/macOS/WandBLE.m` (Objective-C + CoreBluetooth)
- Build: `Assets/Plugins/macOS/build_plugin.sh` → `WandBLE.bundle`
- **Must quit and reopen Unity editor after recompiling** (plugin is cached in memory)

### Known Issue: Orientation Accuracy

Pitch (X) tracks correctly. Yaw and Roll show ~half expected angle and jump erratically. All three use the same `angleToDeg()` formula. Root cause under investigation — see memory file `project_wand_hardware.md` for full details.

### Wand Swing Detection — Acceleration Macro-Delta

**Status**: Rebuilt April 2026. Evolved through multiple approaches: gyro threshold → gyro + EMA/intent buffer → acceleration-based jerk detection → **macro-delta** (current). Previous gyro-based version backed up as `InputManager_GyroV4.cs.bak`.

**Why acceleration over gyro**: Gyro rotation data can't distinguish intentional swings from hand rebounds — both produce angular velocity. Acceleration measures actual hand force, making rebounds naturally weaker. The firmware now sends `ACC x y z` (accelerometer frame 0x51) alongside `ROT` and `ORI`.

**Core algorithm — Macro-Delta with lookback window**:

Instead of comparing acceleration frame-to-frame (which catches pre-swing wind-up and deceleration spikes), we compare current acceleration to acceleration `accelLookbackTime` seconds ago. Mathematically, this is equivalent to summing all frame deltas over the window (telescoping sum: `A_n - A_0`), but requires only one subtraction.

This absorbs:
- **Pre-swing wind-up**: Hand cocks backward before a swing (brief opposite spike)
- **Deceleration whip**: Hand decelerates at end of swing (opposite spike)
- Both are 1-2 frames vs 6-8 frames of sustained swing → net vector stays correct

**Pipeline**:
1. **Button-press debounce**: Ignore input for `buttonDebounceTime` after wand button press
2. **Accel history queue**: Enqueue `(time, accel)` each frame, dequeue entries older than `accelLookbackTime`
3. **Macro-delta**: `currentAccel - oldestInQueue` = net force over lookback window
4. **Axis mapping**: Extract horizontal/vertical from mapped IMU axes (configurable)
5. **Threshold + cooldown**: Fire swing if dominant axis exceeds `accelSwingThreshold`, with per-direction cooldown and opposite-direction rebound suppression
6. **Clear history on fire**: Prevents re-triggering on the same motion's tail

**Important — no consume pattern for acceleration**: Unlike gyro `ROT` data, acceleration atomics in the native plugin are NOT zeroed after reading. This is critical: if Unity runs faster than BLE, `current == prev` → delta = 0 (correct). Consuming would create phantom deltas.

| Parameter | Default | Description |
|-----------|---------|-------------|
| `accelSwingThreshold` | 80 | Minimum macro-delta magnitude to register swing (g×100 units) |
| `accelLookbackTime` | 0.1s | How far back to compare acceleration |
| `horizontalAxis` | 1 | IMU axis for left/right (0=X, 1=Y, 2=Z) |
| `verticalAxis` | 2 | IMU axis for up/down (0=X, 1=Y, 2=Z) |
| `buttonDebounceTime` | 0.1s | Ignore swing input after button press |
| `swingCooldown` | 0.3s | Per-direction cooldown after swing fires |
| `reboundSuppression` | 0.25s | Suppress opposite direction after swing |
| `mouseSwingThreshold` | 10 | Threshold for mouse fallback (non-wand) |

**Debug visualizer**: Set `debugMoveCursor = true` in Inspector to show a red dot on screen that moves with the macro-delta vector. Useful for axis mapping discovery and threshold tuning.

**Vertical axis is negated** in code (`-macroDelta[verticalAxis]`) to match Unity screen coordinates.

**Tween interruption fix**: `TweenBridge.cs` now snaps any in-progress tween to its end state before starting a new tween on the same entity, preventing rotation drift from overlapping tweens.

## Input Side Switching (Pepper's Ghost)

The pepper's ghost display shows 4 distinct holograms (one per side). Since wand yaw is unreliable, side switching is done explicitly via Lua.

### InputSide Enum & Remapping (`InputManager.cs`)

`InputSide` enum: `Front`, `Back`, `Left`, `Right`. Set via `InputManager.CurrentSide`.

**Horizontal mirroring**: When `CurrentSide` is `Back` or `Left`, the physical left/right swing booleans are flipped so input feels natural from the player's perspective.

**Rotation axis mapping**: Each side maps swings to different world-space rotation axes:

| Side  | Up/Down axis | Left/Right axis |
|-------|-------------|-----------------|
| Front | X rot       | Y rot           |
| Right | Z rot       | Y rot           |
| Back  | X rot (inv) | Y rot (flipped) |
| Left  | Z rot (inv) | Y rot (flipped) |

Exposed as `SwingUpRot`, `SwingDownRot`, `SwingLeftRot`, `SwingRightRot` Vector3 properties.

### SideBridge (`Assets/Scripts/Bridge/SideBridge.cs`)

MonoBehaviour singleton. Serialized fields: 4 `RectTransform` containers (one per side on a single Canvas) + optional `TMP_FontAsset`.

**Lua API** (`holo.side.*`):

| Function | Description |
|----------|-------------|
| `holo.side.set(side)` | Set active input side (`"front"`, `"back"`, `"left"`, `"right"`, or `"f"`, `"b"`, `"l"`, `"r"`) |
| `holo.side.get()` | Returns current side name |
| `holo.side.text(side, str, opts)` | Spawn TMP text into a side's rect, returns handle |
| `holo.side.remove(handle)` | Destroy a spawned text element |

**Polling values** (updated each frame):

| Field | Type | Description |
|-------|------|-------------|
| `holo.side.current` | string | Current side name |
| `holo.side.direction` | `{x, y, z}` | Forward vector for current side |
| `holo.side.swing_up_rot` | `{rot_x, rot_y, rot_z}` | Rotation to apply on swing up |
| `holo.side.swing_down_rot` | `{rot_x, rot_y, rot_z}` | Rotation to apply on swing down |
| `holo.side.swing_left_rot` | `{rot_x, rot_y, rot_z}` | Rotation to apply on swing left |
| `holo.side.swing_right_rot` | `{rot_x, rot_y, rot_z}` | Rotation to apply on swing right |

**`holo.side.text()` options:**

| Key | Type | Default | Description |
|-----|------|---------|-------------|
| `size` | number | 36 | Font size |
| `color` | string | white | HTML color (e.g. `"#FF0000"`) |
| `duration` | number | 0 (permanent) | Auto-destroy after N seconds |
| `anchor_x` | number | 0.5 | Horizontal anchor (0–1) |
| `anchor_y` | number | 0.5 | Vertical anchor (0–1) |

Fires `"side_changed"` event on switch. Resets to Front on experience reload.

### Scene Setup

1. Add `SideBridge` component to a GameObject in MainScene
2. Create a single Canvas with 4 `RectTransform` children (front/back/left/right)
3. Assign the 4 rects to SideBridge's serialized fields in Inspector
4. Optionally assign a `TMP_FontAsset`

## Shared Lua Libraries (`StreamingAssets/lib/`)

Experiences can `require("libname")` to load reusable game libraries. Module cache clears on reload.

| Library | Purpose |
|---------|---------|
| `fsm` | Finite state machine (enter/update/exit per state) |
| `turns` | Turn-based multiplayer: player management, elimination, skip, reverse, scoring |
| `pattern` | Gesture sequence matching with time limits |
| `meter` | Value tracking with min/max and threshold callbacks |
| `streak` | Consecutive hit/miss tracking with multipliers |
| `deck` | Card deck: shuffle, draw, discard, reshuffle |
| `hud` | Named UI element management across sides and 3D text |

Libraries are decoupled from `holo.*` where possible. Games call `lib:input()` / `lib:update(dt)` — the game script glues platform events to library logic.

## Experience Settings (`holo.settings`)

Experiences can configure global engine behavior:

| Setting | Effect |
|---------|--------|
| `uniform_sides` (bool) | All 4 sides show front camera texture; input always uses front mapping |
| `flip_sides_y` (bool) | Sets localScale.y=1 on side rects (default -1 for pepper's ghost reflection) |

Settings auto-reset on experience reload. Extend via `SettingsBridge.ApplySetting()`.

## UI Prefabs (`holo.side.prefab`)

| Function | Description |
|----------|-------------|
| `holo.side.prefab(side, name, opts)` | Spawn UI prefab from `Resources/UI/` into side rect, returns handle |
| `holo.side.set_fill(handle, element, amount)` | Set Image.fillAmount via UIAccessor |
| `holo.side.set_color(handle, element, color)` | Set Image.color via UIAccessor |

UI prefabs use `UIAccessor` component (case-insensitive name lookup) to expose named child components.

## Audio API

| Function | Description |
|----------|-------------|
| `holo.play_sound(name, {volume})` | One-shot SFX from `Resources/Audio/` (pooled AudioSources) |
| `holo.play_music(name, {loop, volume, pitch, channel})` | Named music channel (default "music") |
| `holo.set_music(channel, {volume, pitch})` | Adjust playing music channel in real-time |
| `holo.stop_music(channel?)` | Stop a music channel |
| `holo.fade_out_music(duration, channel?)` | Fade out a music channel |
| `holo.fade_out_all(duration)` | Fade out all music channels and active SFX |

Multiple music channels can play simultaneously (e.g. "music" + "ambience").

## Input Events

| Event | Trigger |
|-------|---------|
| `swing_left/right/up/down` | Rising edge of swing detection |
| `swing_circle` | All 4 directions hit within 2s window |
| `button_press` | Rising edge of wand button or mouse left click |

## PrefabRegistry

Auto-loads prefabs from `Resources/Prefabs/` by name (case-insensitive). Falls back to Unity primitives. No inspector list needed — just drop prefabs in the folder.

## Cauldron Chaos Demo (`experiences/cauldron_chaos/`)

Multiplayer party game showcasing all platform features. Flow:
- **Lobby**: Button press cycles player count (2-4), circle gesture starts
- **Intro**: Cinematic cauldron entrance with VO
- **Gameplay**: Turn-based pattern matching with spell cards, streak system, shared stability meter
- **Audio**: Dynamic music pitch/boiling volume based on meter tension (ramps after |meter| > 33)

Audio assets needed in `Resources/Audio/`: `lobby_music`, `game_music`, `boiling`, `vo_player_count`, `vo_lobby_start`, `vo_lobby_start2`, `vo_intro`, `game_player_1` through `game_player_4`, `game_yikes`, `game_eliminated`, `game_win1`, `game_win2`

## Conventions

- C# classes: PascalCase. Private fields: `_camelCase`
- Lua API: `snake_case` (`holo.spawn`, `holo.play_sound`, `swing_left`)
- One class per file. Bridges are static with `Register()` entry points
- Singletons use `FindAnyObjectByType` pattern — do NOT auto-add components via `AddComponent()`, let the user add them manually in the Inspector
- Experiences: `StreamingAssets/experiences/{name}/manifest.json` + `main.lua`
- Available primitives for `holo.spawn()`: cube, sphere, cylinder, plane, capsule, quad

## Key Dependencies

- Unity Input System 1.14.0
- Universal Render Pipeline 17.1.0
- MoonSharp (embedded plugin)
