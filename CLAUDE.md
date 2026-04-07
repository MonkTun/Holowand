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
| Orientation | `ORI <roll*10> <pitch*10> <yaw*10>\n` | Every 100ms, always |
| Mag cal | `MAGCAL=START\n` / `MAGCAL=DONE\n` | Long-press (3s) toggle |

### IMU Data Conversion

- Angle: `raw / 32768.0 * 180.0` → degrees, sent as `lroundf(deg * 10)` (tenths)
- Gyro: `raw / 32768.0 * 2000.0` → DPS, dead zone < 3.0, scaled `* 3.0`
- Unity divides by 10 to recover degrees; negates roll and yaw for coordinate system match

### Magnetometer Calibration

Long-press button (3+ seconds) to toggle: first starts cal, second ends and saves. During cal, rotate wand in figure-8. Uses IMU register 0x01 (CALSW) via UART write protocol.

### Native Plugin

- Source: `Assets/Plugins/macOS/WandBLE.m` (Objective-C + CoreBluetooth)
- Build: `Assets/Plugins/macOS/build_plugin.sh` → `WandBLE.bundle`
- **Must quit and reopen Unity editor after recompiling** (plugin is cached in memory)

### Known Issue: Orientation Accuracy

Pitch (X) tracks correctly. Yaw and Roll show ~half expected angle and jump erratically. All three use the same `angleToDeg()` formula. Root cause under investigation — see memory file `project_wand_hardware.md` for full details.

### Known Issue: Wand Swing Detection Sensitivity

**Status**: Partially fixed, still needs tuning. False positives persist — the wand registers swings when the user only presses a button or makes tiny movements.

**Root cause**: The BLE protocol sends gyro rotation data (`ROT <x> <y>`) which arrives in bursts with duplicate frames and zero-gaps between packets. The native plugin uses `ConsumeRotation` — values repeat for 2 frames then go to zero until the next BLE packet.

**What was tried (April 2026)**:

1. **Simple threshold increase** (`swingThreshold`): Didn't help alone — even high thresholds (50) don't prevent false triggers because wand jitter can spike briefly.

2. **Consecutive-frame confirmation** (`swingConfirmFrames`): Required N consecutive frames above threshold. Failed because BLE data pattern is `value, value, 0, 0, value, value` — the zero-gap frames reset the counter every time, so it never reached the target.

3. **Time-window confirmation** (current approach): Instead of consecutive frames, count hits within a time window (0.15s). Tolerates BLE gaps. This works better but still has issues:
   - Counter wasn't expiring stale hits → fixed by resetting when window expires with no new hit
   - Threshold too low meant tiny drift exceeded it → raised default to 10
   - Still gets false positives when pressing button causes slight hand movement

**Current tunable parameters** (all serialized, tunable in Inspector):

| Parameter | Default | Description |
|-----------|---------|-------------|
| `swingThreshold` | 10 | Minimum scaled input magnitude to count as a candidate |
| `swingConfirmHits` | 2 | Number of hits needed within the window to fire |
| `swingConfirmWindow` | 0.15s | Time window for accumulating hits |
| `swingCooldown` | 0.3s | Cooldown after a swing fires before same direction can fire again |
| `wandSensitivity` | 0.05 | Multiplier on raw wand gyro values |

**Scaled wand values observed**: Idle jitter ~0.5-8, gentle movement ~5-10, real swings ~20-80.

**Ideas not yet tried**:
- Require minimum *duration* of sustained motion (not just spike count)
- Use acceleration (change in velocity) rather than raw velocity — a swing has a clear ramp-up signature
- Debounce: ignore all input for a short window after button press events
- Separate thresholds for wand vs mouse (wand is noisier)
- Low-pass filter on wand input to smooth out spikes before threshold check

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
