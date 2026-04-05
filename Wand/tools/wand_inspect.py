"""Debug tool — connects to MagicWand and lists all BLE services and characteristics."""

import asyncio
from bleak import BleakClient, BleakScanner

DEVICE_NAME = "MagicWand"

async def main():
    print("Scanning...")
    device = await BleakScanner.find_device_by_name(DEVICE_NAME, timeout=10)
    if device is None:
        print("Not found")
        return
    print("Connecting...")
    async with BleakClient(device) as client:
        print("Connected — listing all services and characteristics:")
        for service in client.services:
            print(f"\nService: {service.uuid}")
            for char in service.characteristics:
                print(f"  Char: {char.uuid} | Properties: {char.properties}")

asyncio.run(main())
