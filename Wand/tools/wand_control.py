"""
Standalone wand-to-mouse controller (macOS only).
Not needed when running the Holowand Unity app — the app handles BLE natively.
Useful for testing the wand outside of Unity.

Requirements: pip3 install bleak pyobjc-framework-Quartz
"""

import asyncio
import Quartz
from bleak import BleakClient, BleakScanner

DEVICE_NAME = "MagicWand"
CHARACTERISTIC_UUID = "6E400003-B5A3-F393-E0A9-E50E24DCCA9E"

SENSITIVITY_X = 0.2
SENSITIVITY_Y = 0.2
SMOOTHING = 0.3

dragging = False
smooth_dx = 0.0
smooth_dy = 0.0
buffer = ""


def move_mouse_relative(dx, dy):
    pos = Quartz.CGEventGetLocation(Quartz.CGEventCreate(None))
    new_pos = (pos.x + dx, pos.y + dy)
    event = Quartz.CGEventCreateMouseEvent(None, Quartz.kCGEventMouseMoved, new_pos, 0)
    Quartz.CGEventSetIntegerValueField(event, Quartz.kCGMouseEventDeltaX, int(dx))
    Quartz.CGEventSetIntegerValueField(event, Quartz.kCGMouseEventDeltaY, int(dy))
    Quartz.CGEventPost(Quartz.kCGHIDEventTap, event)


def mouse_down():
    pos = Quartz.CGEventGetLocation(Quartz.CGEventCreate(None))
    event = Quartz.CGEventCreateMouseEvent(None, Quartz.kCGEventLeftMouseDown, pos, Quartz.kCGMouseButtonLeft)
    Quartz.CGEventPost(Quartz.kCGHIDEventTap, event)


def mouse_up():
    pos = Quartz.CGEventGetLocation(Quartz.CGEventCreate(None))
    event = Quartz.CGEventCreateMouseEvent(None, Quartz.kCGEventLeftMouseUp, pos, Quartz.kCGMouseButtonLeft)
    Quartz.CGEventPost(Quartz.kCGHIDEventTap, event)


def reset_smoothing():
    global smooth_dx, smooth_dy
    smooth_dx = 0.0
    smooth_dy = 0.0


def handle_data(sender, raw: bytearray):
    global dragging, smooth_dx, smooth_dy, buffer

    buffer += raw.decode("utf-8", errors="ignore")
    lines = buffer.split("\n")
    buffer = lines[-1]

    for line in lines[:-1]:
        line = line.strip()
        if not line:
            continue

        if line == "BTN=ON" and not dragging:
            mouse_down()
            dragging = True
            print("drag on")

        elif line == "BTN=OFF" and dragging:
            mouse_up()
            dragging = False
            reset_smoothing()
            print("drag off")

        elif line.startswith("ROT ") and dragging:
            parts = line.split()
            if len(parts) == 3:
                try:
                    x = int(parts[1])
                    y = int(parts[2])

                    raw_dx = x * SENSITIVITY_X
                    raw_dy = y * SENSITIVITY_Y

                    smooth_dx = smooth_dx * SMOOTHING + raw_dx * (1 - SMOOTHING)
                    smooth_dy = smooth_dy * SMOOTHING + raw_dy * (1 - SMOOTHING)

                    dx = int(smooth_dx)
                    dy = int(smooth_dy)

                    if dx != 0 or dy != 0:
                        move_mouse_relative(dx, dy)
                except ValueError:
                    pass

async def main():
    print("Scanning for MagicWand...")
    device = await BleakScanner.find_device_by_name(DEVICE_NAME, timeout=10)

    if device is None:
        print("Could not find MagicWand — make sure it's powered on")
        return

    print(f"Found {device.name}, connecting...")

    try:
        async with BleakClient(device) as client:
            print("Connected!")
            await client.start_notify(CHARACTERISTIC_UUID, handle_data)
            print("Listening for wand input — hold button and move")
            while True:
                await asyncio.sleep(0.01)
    except Exception as e:
        print(f"Error: {e}")
    finally:
        if dragging:
            mouse_up()

if __name__ == "__main__":
    asyncio.run(main())
