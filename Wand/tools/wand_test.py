"""Debug tool — connects to MagicWand and prints all raw BLE notifications."""

import asyncio
from bleak import BleakClient, BleakScanner

DEVICE_NAME = "MagicWand"
CHARACTERISTIC_UUID = "6E400003-B5A3-F393-E0A9-E50E24DCCA9E"

def handle_data(sender, raw: bytearray):
    print(f"RAW: {raw}")

async def main():
    print("Scanning...")
    device = await BleakScanner.find_device_by_name(DEVICE_NAME, timeout=10)
    if device is None:
        print("Not found")
        return
    print("Connecting...")
    async with BleakClient(device) as client:
        print("Connected — press the button and move the wand")
        await client.start_notify(CHARACTERISTIC_UUID, handle_data)
        try:
            while True:
                await asyncio.sleep(0.01)
        except KeyboardInterrupt:
            pass

asyncio.run(main())
