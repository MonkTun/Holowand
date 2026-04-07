/**
 * WandBLE — Native CoreBluetooth plugin for Unity (macOS).
 *
 * Scans for a BLE peripheral named "MagicWand", connects, subscribes to
 * notifications on the UART TX characteristic, and parses the wand's
 * text protocol (BTN=ON/OFF, ROT x y, ORI roll pitch yaw).
 *
 * All state is exposed via simple C functions that Unity polls each frame.
 *
 * Build:
 *   clang -dynamiclib -fobjc-arc -framework CoreBluetooth -framework Foundation \
 *         -arch arm64 -mmacosx-version-min=10.15 \
 *         -o WandBLE.bundle WandBLE.m
 */

#import <Foundation/Foundation.h>
#import <CoreBluetooth/CoreBluetooth.h>
#include <stdatomic.h>

// ── BLE identifiers (Nordic UART Service) ──────────────────────────────────
static NSString *const kServiceUUID = @"6E400001-B5A3-F393-E0A9-E50E24DCCA9E";
static NSString *const kCharUUID    = @"6E400003-B5A3-F393-E0A9-E50E24DCCA9E";
static NSString *const kDeviceName  = @"MagicWand";

// ── Shared state (written from BLE queue, read from Unity main thread) ─────
//    Using atomics for thread-safe access without locks.
static _Atomic int g_state  = 0;   // 0=disconnected 1=scanning 2=connecting 3=connected
static _Atomic int g_button = 0;   // 0=released 1=pressed
static _Atomic int g_rotX   = 0;
static _Atomic int g_rotY   = 0;
static _Atomic int g_accX   = 0;   // acceleration in hundredths of g
static _Atomic int g_accY   = 0;
static _Atomic int g_accZ   = 0;

// Orientation angles (×10 fixed-point from firmware, stored as raw ints)
// Divide by 10.0 on the C# side to get degrees.
static _Atomic int g_roll   = 0;   // roll  in tenths of degrees
static _Atomic int g_pitch  = 0;   // pitch in tenths of degrees
static _Atomic int g_yaw    = 0;   // yaw   in tenths of degrees

// ── Internal objects ───────────────────────────────────────────────────────
static CBCentralManager *g_central   = nil;
static CBPeripheral     *g_peripheral = nil;
static dispatch_queue_t  g_bleQueue  = nil;
static NSMutableString  *g_buffer    = nil;   // line-assembly buffer (BLE queue only)

// Forward declaration
@interface WandBLEDelegate : NSObject <CBCentralManagerDelegate, CBPeripheralDelegate>
@end

// ── Delegate implementation ────────────────────────────────────────────────
@implementation WandBLEDelegate

// --- Central Manager ---

- (void)centralManagerDidUpdateState:(CBCentralManager *)central {
    switch (central.state) {
        case CBManagerStatePoweredOn:
            NSLog(@"[WandBLE] Bluetooth powered on");
            if (atomic_load(&g_state) == 1) {   // scanning was requested
                [central scanForPeripheralsWithServices:nil
                                               options:@{CBCentralManagerScanOptionAllowDuplicatesKey: @NO}];
            }
            break;
        case CBManagerStatePoweredOff:
            NSLog(@"[WandBLE] Bluetooth is OFF — turn it on in System Settings");
            atomic_store(&g_state, 0);
            break;
        case CBManagerStateUnauthorized:
            NSLog(@"[WandBLE] Bluetooth access denied — grant permission in System Settings > Privacy");
            atomic_store(&g_state, 0);
            break;
        default:
            break;
    }
}

- (void)centralManager:(CBCentralManager *)central
 didDiscoverPeripheral:(CBPeripheral *)peripheral
     advertisementData:(NSDictionary<NSString *,id> *)advertisementData
                  RSSI:(NSNumber *)RSSI {
    if (![peripheral.name isEqualToString:kDeviceName]) return;

    NSLog(@"[WandBLE] Found %@ (RSSI %@), connecting…", peripheral.name, RSSI);
    g_peripheral = peripheral;
    atomic_store(&g_state, 2);   // connecting
    [central stopScan];
    [central connectPeripheral:peripheral options:nil];
}

- (void)centralManager:(CBCentralManager *)central
  didConnectPeripheral:(CBPeripheral *)peripheral {
    NSLog(@"[WandBLE] Connected to %@", peripheral.name);
    peripheral.delegate = (id<CBPeripheralDelegate>)self;
    [peripheral discoverServices:@[[CBUUID UUIDWithString:kServiceUUID]]];
}

- (void)centralManager:(CBCentralManager *)central
didFailToConnectPeripheral:(CBPeripheral *)peripheral
                 error:(NSError *)error {
    NSLog(@"[WandBLE] Failed to connect: %@", error.localizedDescription);
    atomic_store(&g_state, 0);
    atomic_store(&g_button, 0);
    g_peripheral = nil;
    // Restart scanning
    atomic_store(&g_state, 1);
    [central scanForPeripheralsWithServices:nil
                                   options:@{CBCentralManagerScanOptionAllowDuplicatesKey: @NO}];
}

- (void)centralManager:(CBCentralManager *)central
didDisconnectPeripheral:(CBPeripheral *)peripheral
                 error:(NSError *)error {
    NSLog(@"[WandBLE] Disconnected: %@", error ? error.localizedDescription : @"clean");
    atomic_store(&g_state, 0);
    atomic_store(&g_button, 0);
    atomic_store(&g_rotX, 0);
    atomic_store(&g_rotY, 0);
    atomic_store(&g_accX, 0);
    atomic_store(&g_accY, 0);
    atomic_store(&g_accZ, 0);
    atomic_store(&g_roll, 0);
    atomic_store(&g_pitch, 0);
    atomic_store(&g_yaw, 0);
    g_peripheral = nil;
    [g_buffer setString:@""];

    // Auto-reconnect: start scanning again
    atomic_store(&g_state, 1);
    [central scanForPeripheralsWithServices:nil
                                   options:@{CBCentralManagerScanOptionAllowDuplicatesKey: @NO}];
}

// --- Peripheral ---

- (void)peripheral:(CBPeripheral *)peripheral
didDiscoverServices:(NSError *)error {
    if (error) {
        NSLog(@"[WandBLE] Service discovery error: %@", error.localizedDescription);
        return;
    }
    CBUUID *target = [CBUUID UUIDWithString:kServiceUUID];
    for (CBService *service in peripheral.services) {
        if ([service.UUID isEqual:target]) {
            [peripheral discoverCharacteristics:@[[CBUUID UUIDWithString:kCharUUID]]
                                     forService:service];
        }
    }
}

- (void)peripheral:(CBPeripheral *)peripheral
didDiscoverCharacteristicsForService:(CBService *)service
             error:(NSError *)error {
    if (error) {
        NSLog(@"[WandBLE] Characteristic discovery error: %@", error.localizedDescription);
        return;
    }
    CBUUID *target = [CBUUID UUIDWithString:kCharUUID];
    for (CBCharacteristic *c in service.characteristics) {
        if ([c.UUID isEqual:target]) {
            [peripheral setNotifyValue:YES forCharacteristic:c];
            atomic_store(&g_state, 3);   // connected
            NSLog(@"[WandBLE] Subscribed to notifications — ready");
        }
    }
}

- (void)peripheral:(CBPeripheral *)peripheral
didUpdateValueForCharacteristic:(CBCharacteristic *)characteristic
             error:(NSError *)error {
    if (error || !characteristic.value) return;

    NSString *chunk = [[NSString alloc] initWithData:characteristic.value
                                            encoding:NSUTF8StringEncoding];
    if (!chunk) return;

    [g_buffer appendString:chunk];

    // Split on newlines, process complete lines
    NSArray<NSString *> *lines = [g_buffer componentsSeparatedByString:@"\n"];
    // Last element is the incomplete tail — keep it in the buffer
    [g_buffer setString:[lines lastObject]];

    for (NSUInteger i = 0; i < lines.count - 1; i++) {
        NSString *line = [lines[i] stringByTrimmingCharactersInSet:
                          [NSCharacterSet whitespaceAndNewlineCharacterSet]];
        if (line.length == 0) continue;

        if ([line isEqualToString:@"BTN=ON"]) {
            atomic_store(&g_button, 1);
        } else if ([line isEqualToString:@"BTN=OFF"]) {
            atomic_store(&g_button, 0);
        } else if ([line hasPrefix:@"ROT "]) {
            NSArray<NSString *> *parts = [line componentsSeparatedByString:@" "];
            if (parts.count == 3) {
                atomic_store(&g_rotX, [parts[1] intValue]);
                atomic_store(&g_rotY, [parts[2] intValue]);
            }
        } else if ([line hasPrefix:@"ACC "]) {
            NSArray<NSString *> *parts = [line componentsSeparatedByString:@" "];
            if (parts.count == 4) {
                atomic_store(&g_accX, [parts[1] intValue]);
                atomic_store(&g_accY, [parts[2] intValue]);
                atomic_store(&g_accZ, [parts[3] intValue]);
            }
        } else if ([line hasPrefix:@"ORI "]) {
            NSArray<NSString *> *parts = [line componentsSeparatedByString:@" "];
            if (parts.count == 4) {
                atomic_store(&g_roll,  [parts[1] intValue]);
                atomic_store(&g_pitch, [parts[2] intValue]);
                atomic_store(&g_yaw,   [parts[3] intValue]);
            }
        }
    }
}

@end

// ── Static delegate instance ───────────────────────────────────────────────
static WandBLEDelegate *g_delegate = nil;

// ═══════════════════════════════════════════════════════════════════════════
// C API — called from Unity via [DllImport("WandBLE")]
// ═══════════════════════════════════════════════════════════════════════════

void WandBLE_Initialize(void) {
    if (g_delegate) return;                       // already initialised
    g_delegate  = [[WandBLEDelegate alloc] init];
    g_buffer    = [NSMutableString new];
    g_bleQueue  = dispatch_queue_create("com.holowand.ble", DISPATCH_QUEUE_SERIAL);
    g_central   = [[CBCentralManager alloc] initWithDelegate:g_delegate
                                                       queue:g_bleQueue];
    NSLog(@"[WandBLE] Initialized");
}

void WandBLE_StartScan(void) {
    if (!g_central) WandBLE_Initialize();
    atomic_store(&g_state, 1);
    if (g_central.state == CBManagerStatePoweredOn) {
        [g_central scanForPeripheralsWithServices:nil
                                          options:@{CBCentralManagerScanOptionAllowDuplicatesKey: @NO}];
    }
    // If not yet powered on, centralManagerDidUpdateState will start scanning
}

void WandBLE_StopScan(void) {
    if (g_central) [g_central stopScan];
}

void WandBLE_Disconnect(void) {
    if (g_central && g_peripheral) {
        [g_central cancelPeripheralConnection:g_peripheral];
    }
    g_peripheral = nil;
    atomic_store(&g_state, 0);
    atomic_store(&g_button, 0);
    atomic_store(&g_rotX, 0);
    atomic_store(&g_rotY, 0);
    atomic_store(&g_accX, 0);
    atomic_store(&g_accY, 0);
    atomic_store(&g_accZ, 0);
    atomic_store(&g_roll, 0);
    atomic_store(&g_pitch, 0);
    atomic_store(&g_yaw, 0);
    [g_buffer setString:@""];
}

int  WandBLE_GetState(void)  { return atomic_load(&g_state);  }
int  WandBLE_GetButton(void) { return atomic_load(&g_button); }
int  WandBLE_GetRotX(void)   { return atomic_load(&g_rotX);   }
int  WandBLE_GetRotY(void)   { return atomic_load(&g_rotY);   }
int  WandBLE_GetRoll(void)   { return atomic_load(&g_roll);   }
int  WandBLE_GetPitch(void)  { return atomic_load(&g_pitch);  }
int  WandBLE_GetYaw(void)    { return atomic_load(&g_yaw);    }

void WandBLE_ConsumeRotation(void) {
    atomic_store(&g_rotX, 0);
    atomic_store(&g_rotY, 0);
}

int  WandBLE_GetAccX(void)  { return atomic_load(&g_accX); }
int  WandBLE_GetAccY(void)  { return atomic_load(&g_accY); }
int  WandBLE_GetAccZ(void)  { return atomic_load(&g_accZ); }

void WandBLE_ConsumeAcceleration(void) {
    atomic_store(&g_accX, 0);
    atomic_store(&g_accY, 0);
    atomic_store(&g_accZ, 0);
}

void WandBLE_Shutdown(void) {
    WandBLE_Disconnect();
    if (g_central) [g_central stopScan];
    g_central    = nil;
    g_delegate   = nil;
    g_buffer     = nil;
    g_bleQueue   = nil;
    NSLog(@"[WandBLE] Shut down");
}
