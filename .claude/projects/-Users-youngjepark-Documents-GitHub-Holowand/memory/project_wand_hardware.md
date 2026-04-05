---
name: Wand Hardware Setup
description: Complete hardware specs, BLE protocol, IMU details, firmware architecture, and orientation calibration findings for the MagicWand controller
type: project
---

## Hardware

- **MCU**: ESP32-C6 with native USB JTAG/serial (no external CH340/CP2102 chip)
- **IMU**: Yahboom 10-axis IMU module (https://yahboom.com/study/imu), Wit Motion WT901-compatible protocol
  - Sensors confirmed via frame detection: Accelerometer (0x51), Gyroscope (0x52), Angle (0x53), Magnetometer (0x54) — all YES
  - UART at 9600 baud, connected to ESP32 GPIO4 (RX) and GPIO5 (TX)
  - 11-byte frame format: `0x55 [id] [8 data bytes] [checksum]`
- **Button**: GPIO 0, INPUT_PULLUP (LOW = pressed, HIGH = released)
- **USB port**: `/dev/cu.usbmodem2101` on macOS

## Arduino IDE Setup

- Board: **ESP32C6 Dev Module** (not generic ESP32 — it has native USB)
- Partition Scheme: **Default 4MB with spiffs** (required or build fails with `{build.partitions}.csv` error)
- USB CDC On Boot: **Enabled** (required for Serial Monitor output over USB — without this, Serial.println goes nowhere)
- Serial Monitor baud: **115200**
- The .ino file must be inside a folder with the same name: `wand/wand.ino`
- If upload fails with "Failed to connect": hold BOOT, press RST, release RST, release BOOT, then Upload immediately

## BLE Protocol

- Service UUID: `6E400001-B5A3-F393-E0A9-E50E24DCCA9E` (Nordic UART Service)
- Characteristic UUID: `6E400003-B5A3-F393-E0A9-E50E24DCCA9E` (NOTIFY only)
- Device name: `"MagicWand"`
- All messages are UTF-8 text, newline-terminated

### Messages (Wand → App)

| Message | Format | When sent | Description |
|---------|--------|-----------|-------------|
| Button | `BTN=ON\n` / `BTN=OFF\n` | On press/release | Button state change |
| Rotation | `ROT <x> <y>\n` | While button held, per gyro frame | Gyroscope rotation speed (scaled ints) |
| Orientation | `ORI <roll*10> <pitch*10> <yaw*10>\n` | Every 100ms always | Absolute orientation in tenths of degrees |
| Mag cal | `MAGCAL=START\n` / `MAGCAL=DONE\n` | On long-press toggle | Magnetometer calibration state |

### Data Pipeline

```
IMU (UART 9600) → ESP32 firmware → BLE NOTIFY → CoreBluetooth plugin (WandBLE.m) → C# WandConnection.cs → Lua API
```

## IMU Angle Conversion

- **This Yahboom unit uses ×360 scaling** (not ×180 like standard WT901): `angleToDeg(raw) = raw / 32768.0f * 360.0f`
- This was determined empirically (2026-04-04) — ×180 consistently gave exactly half the expected angle
- Yahboom's own docs say ×180, but this specific unit outputs half-range. The ×360 fix was validated with multiple controlled tests.
- Firmware sends: `lroundf(degrees * 10)` as integer (tenths of degrees for precision without floats)
- Unity receives: `value / 10f` then `NormalizeAngle()` to clamp to ±180°
- Roll and Yaw are negated in Unity (`-value / 10f`) to match Unity's coordinate system

## Gyroscope (ROT) Pipeline

- Only sent while button is held (`armed && deviceConnected`)
- Raw gyro → DPS: `raw / 32768.0f * 2000.0f` (±2000 DPS range)
- Dead zone: values < 3.0 DPS set to 0
- Scaling: `rotX = -gz * 3.0`, `rotY = gy * 3.0`
- ROT is for swing/gesture detection; ORI is for absolute orientation

## IMU Configuration (set at startup)

- **9-axis fusion mode** (register 0x24 = 0x0000): uses magnetometer for yaw stabilization
- Config saved to IMU flash (register 0x00 = 0x0000) so it persists across power cycles
- 6-axis mode (0x0001) was tested but performed worse — more drift, less accuracy

## Magnetometer Calibration

- Triggered by long-press (hold button ≥ 3 seconds, release)
- First long-press: starts mag cal (IMU register 0x01 = 0x0007)
- Second long-press: ends mag cal (register 0x01 = 0x0000) + explicit save (register 0x00 = 0x0000)
- Calibration persists in IMU flash across firmware updates and power cycles
- **Must be done in the actual usage environment** — calibrating away from electronics then using near a monitor makes it worse
- Calibration procedure: 6 static positions (forward, right, back, left, up, down) for 3 sec each, then 10 sec of slow tumbling/figure-8
- Protocol: write `0xFF 0xAA <reg> <lo> <hi>` to IMU via UART

## Yaw Smoothing (Unity side)

- Low-pass filter in WandConnection.cs smooths raw yaw to reduce overshoot from IMU Kalman filter settling
- Uses shortest-path angular interpolation (via NormalizeAngle on delta) to avoid jumps at ±180°
- `smoothingSpeed` (default 10, configurable in Inspector): higher = more responsive, lower = smoother
- Smoothing is applied before RelativeYaw computation

## Native Plugin (macOS)

- Source: `Assets/Plugins/macOS/WandBLE.m` (Objective-C, CoreBluetooth framework)
- Compiled: `Assets/Plugins/macOS/WandBLE.bundle`
- Build: `Assets/Plugins/macOS/build_plugin.sh` (clang, arm64, macOS 10.15+)
- Uses dedicated dispatch queue (`com.holowand.ble`) for thread safety
- Atomics for all shared state between BLE queue and Unity main thread
- Auto-reconnects on disconnect (starts scanning again)
- **Unity caches native plugins in memory — must quit and reopen editor after recompiling**

## Orientation Investigation Log (2026-04-04)

### What was fixed (successful)

1. **Half-angle scaling**: Changed `angleToDeg` from `raw / 32768 * 180` to `raw / 32768 * 360`. This specific Yahboom unit outputs half the int16 range for a given angle compared to standard WT901. Controlled tests confirmed ×360 gives ~164° for 180° physical rotation and ~100° for 90° (within ~10% margin of hand measurement + magnetic distortion).

2. **9-axis fusion mode**: Enabled via register 0x24 = 0x0000 at startup. Without this, yaw was purely gyro-integrated and drifted significantly. With 9-axis mode, the magnetometer provides an absolute heading reference.

3. **Magnetometer calibration**: Added long-press button trigger to start/stop calibration. The IMU stores hard/soft iron offsets in flash. After calibration, stationary yaw is rock-solid (0.1° fluctuation).

4. **Unity smoothing filter**: Added angular low-pass filter to WandConnection.cs. Eliminates the "overshoot then settle" visual jitter from the IMU's Kalman filter convergence.

5. **NormalizeAngle on orientation**: ×360 scaling produces values beyond ±180°. Added NormalizeAngle() wrapper to keep all angles in [-180, +180] range for the rest of the Unity pipeline.

### What didn't work (unsuccessful)

1. **Computing yaw from raw magnetometer (atan2)**: Bypassed the IMU's fusion and used `atan2(magY, magX)` on frame 0x54 data. This gave wildly wrong results (~38° for 90°) because it lacks tilt compensation — when the wand isn't perfectly level, the vertical magnetic field component contaminates the X/Y readings.

2. **6-axis mode (no magnetometer)**: Set register 0x24 = 0x0001. Yaw drifted worse than 9-axis mode and was less accurate. The magnetometer, even with distortion, provides a better absolute reference than gyro-only integration.

3. **Empirical yaw-only multipliers (427, 610)**: Tried separate scaling for yaw vs roll/pitch. Results were inconsistent across tests because magnetic distortion is non-linear — different multipliers gave different errors depending on which direction the wand pointed. The uniform ×360 for all axes was the correct fix.

4. **Various magnetometer calibrations near electronics**: Calibrating the magnetometer far from electronics and then using it near a monitor caused the IMU's fusion filter to fight against actual rotations (rotating 90° then slowly drifting back). The magnetometer must be calibrated in the actual usage environment.

### Remaining limitations

- **~10-15° accuracy**: Yaw accuracy is limited by indoor magnetic distortion. This is a fundamental limitation of magnetometer-based heading near electronics. Adequate for 4-quadrant facing detection (45° margins) and approximate aiming.
- **Settling time**: After fast rotation, the IMU takes 1-3 seconds to fully settle as the Kalman filter converges. The Unity smoothing filter makes this less jarring but doesn't eliminate it.
- **Periodic recalibration needed**: Use `holo.wand.calibrate()` from Lua to reset the front direction when drift accumulates during a session.

## Relevant Files

- `Wand/firmware/wand.ino` — ESP32 firmware (main copy)
- `Assets/Plugins/macOS/WandBLE.m` — native BLE plugin
- `Assets/Scripts/Wand/WandConnection.cs` — Unity wand state manager (smoothing, calibration, facing detection)
- `Assets/Scripts/Bridge/WandBridge.cs` — Lua API for wand
- `Assets/Scripts/Bridge/EntityBridge.cs` — has `holo.rotate_quat()` for quaternion rotation

## Unity Integration

- `WandConnection` component: add to GameManager GameObject manually (don't auto-add)
- Auto-scans on Start, auto-reconnects
- Auto-calibrates yaw reference on first valid orientation data
- `holo.wand.calibrate()` from Lua resets the "front" direction
- Facing detection: front/right/back/left quadrants based on relative yaw
- `mirrorWhenBehind` on InputManager flips left/right swings when user is behind display
- App Info.plist needs `NSBluetoothAlwaysUsageDescription` for Bluetooth permission
