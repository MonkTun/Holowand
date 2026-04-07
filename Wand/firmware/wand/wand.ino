#include <HardwareSerial.h>
#include <BLEDevice.h>
#include <BLEServer.h>
#include <BLEUtils.h>
#include <BLE2902.h>

#define SERVICE_UUID        "6E400001-B5A3-F393-E0A9-E50E24DCCA9E"
#define CHARACTERISTIC_UUID "6E400003-B5A3-F393-E0A9-E50E24DCCA9E"

HardwareSerial imuSerial(1);
const int BUTTON_PIN = 0;

bool armed = false;
bool lastBtn = HIGH;
bool deviceConnected = false;
bool oldDeviceConnected = false;

// Magnetometer calibration state
bool magCalActive = false;
unsigned long btnPressStart = 0;

BLEServer* pServer = nullptr;
BLECharacteristic* pCharacteristic = nullptr;

// Orientation angles (updated from IMU frame 0x53)
float g_roll = 0, g_pitch = 0, g_yaw = 0;
unsigned long lastOriSend = 0;
const unsigned long ORI_INTERVAL = 100; // send orientation every 100ms (10 Hz)

class ServerCallbacks : public BLEServerCallbacks {
  void onConnect(BLEServer* pServer) {
    deviceConnected = true;
    Serial.println("BLE connected");
  }
  void onDisconnect(BLEServer* pServer) {
    deviceConnected = false;
    Serial.println("BLE disconnected");
  }
};

void bleSend(const char* msg) {
  if (deviceConnected) {
    pCharacteristic->setValue((uint8_t*)msg, strlen(msg));
    pCharacteristic->notify();
    delay(10);
  }
}

int16_t toInt16(byte lo, byte hi) {
  return (int16_t)((hi << 8) | lo);
}

float angleToDeg(int16_t raw) {
  return raw / 32768.0f * 360.0f;
}


bool readFrame(byte &id, byte data[8]) {
  static byte buf[11];

  while (imuSerial.available()) {
    if (imuSerial.peek() != 0x55) {
      imuSerial.read();
      continue;
    }
    if (imuSerial.available() < 11) {
      delay(20);
      if (imuSerial.available() < 11) return false;
    }
    for (int i = 0; i < 11; i++) buf[i] = imuSerial.read();
    byte sum = 0;
    for (int i = 0; i < 10; i++) sum += buf[i];
    if (sum != buf[10]) continue;
    id = buf[1];
    for (int i = 0; i < 8; i++) data[i] = buf[2 + i];
    return true;
  }
  return false;
}

float gyroToDps(int16_t raw) {
  return raw / 32768.0f * 2000.0f;
}

// ── WT901 Magnetometer Calibration ──────────────────────────────────
// Protocol: write 0xFF 0xAA <reg> <lowByte> <highByte> to the IMU.
// Register 0x01 = CALSW: 0x07 = start mag cal, 0x00 = end mag cal & save.

void imuWriteReg(byte reg, byte lo, byte hi) {
  imuSerial.write(0xFF);
  imuSerial.write(0xAA);
  imuSerial.write(reg);
  imuSerial.write(lo);
  imuSerial.write(hi);
  delay(100);
}

void startMagCalibration() {
  Serial.println(">>> MAGNETIC CALIBRATION STARTED <<<");
  Serial.println("Slowly rotate the wand in all directions (figure-8)...");
  imuWriteReg(0x01, 0x07, 0x00);  // CALSW = 0x0007 → start mag cal
}

void endMagCalibration() {
  imuWriteReg(0x01, 0x00, 0x00);  // CALSW = 0x0000 → end cal
  imuWriteReg(0x00, 0x00, 0x00);  // Explicit save to flash
  Serial.println(">>> MAGNETIC CALIBRATION SAVED <<<");
}

void setup() {
  Serial.begin(115200);
  delay(2000);
  imuSerial.begin(9600, SERIAL_8N1, 4, 5);  // RX=GP4, TX=GP5
  pinMode(BUTTON_PIN, INPUT_PULLUP);

  Serial.println("IMU started");
  Serial.print("IMU bytes: ");
  Serial.println(imuSerial.available());

  // Use 9-axis fusion mode (register 0x24 = 0x0000)
  // Magnetometer provides absolute heading reference
  imuWriteReg(0x24, 0x00, 0x00);
  Serial.println("IMU set to 9-axis mode (mag-fused yaw)");
  // Save config to IMU flash (register 0x00 = 0x0000)
  imuWriteReg(0x00, 0x00, 0x00);
  Serial.println("IMU config saved");

  BLEDevice::init("MagicWand");
  Serial.println("BLE init ok");

  pServer = BLEDevice::createServer();
  pServer->setCallbacks(new ServerCallbacks());

  BLEService* pService = pServer->createService(SERVICE_UUID);
  pCharacteristic = pService->createCharacteristic(
    CHARACTERISTIC_UUID,
    BLECharacteristic::PROPERTY_NOTIFY
  );
  pCharacteristic->addDescriptor(new BLE2902());
  pService->start();

  BLEAdvertising* pAdvertising = BLEDevice::getAdvertising();
  pAdvertising->addServiceUUID(SERVICE_UUID);
  pAdvertising->setScanResponse(true);
  pAdvertising->start();

  Serial.println("wand ready — waiting for BLE connection");

  // Detect which IMU frame types are available
  Serial.println("Detecting IMU sensors (5 seconds)...");
  bool hasAccel = false, hasGyro = false, hasAngle = false, hasMag = false;
  unsigned long detectEnd = millis() + 5000;
  byte id, data[8];
  while (millis() < detectEnd) {
    if (readFrame(id, data)) {
      if (id == 0x51) hasAccel = true;
      if (id == 0x52) hasGyro  = true;
      if (id == 0x53) hasAngle = true;
      if (id == 0x54) hasMag   = true;
    }
  }
  Serial.print("Accelerometer (0x51): "); Serial.println(hasAccel ? "YES" : "NO");
  Serial.print("Gyroscope     (0x52): "); Serial.println(hasGyro  ? "YES" : "NO");
  Serial.print("Angle         (0x53): "); Serial.println(hasAngle ? "YES" : "NO");
  Serial.print("Magnetometer  (0x54): "); Serial.println(hasMag   ? "YES" : "NO");
  Serial.println(hasMag ? "9-axis IMU — yaw is stable" : "6-axis IMU — yaw will drift");
}

void loop() {
  if (!deviceConnected && oldDeviceConnected) {
    delay(500);
    pServer->startAdvertising();
    Serial.println("Restarting advertising");
    oldDeviceConnected = deviceConnected;
  }
  if (deviceConnected && !oldDeviceConnected) {
    delay(500);
    oldDeviceConnected = deviceConnected;
    Serial.println("Connection stable");
  }

  bool btn = digitalRead(BUTTON_PIN);
  if (btn != lastBtn) {
    delay(50);
    btn = digitalRead(BUTTON_PIN);
  }

  if (lastBtn == HIGH && btn == LOW) {
    // Button just pressed — record time
    btnPressStart = millis();
    armed = true;
    bleSend("BTN=ON\n");
    Serial.println("BTN=ON");
  }
  if (lastBtn == LOW && btn == HIGH) {
    // Button just released — check if it was a long press (3+ seconds)
    if (millis() - btnPressStart >= 3000) {
      if (!magCalActive) {
        magCalActive = true;
        startMagCalibration();
        bleSend("MAGCAL=START\n");
      } else {
        magCalActive = false;
        endMagCalibration();
        bleSend("MAGCAL=DONE\n");
      }
    }
    armed = false;
    bleSend("BTN=OFF\n");
    Serial.println("BTN=OFF");
  }
  lastBtn = btn;

  byte id, data[8];
  if (readFrame(id, data)) {
    if (id == 0x52) {
      // Gyroscope — send rotation speed while armed
      if (armed && deviceConnected) {
        int16_t gyRaw = toInt16(data[2], data[3]);
        int16_t gzRaw = toInt16(data[4], data[5]);

        float gy = gyroToDps(gyRaw);
        float gz = gyroToDps(gzRaw);

        if (abs(gz) < 3.0) gz = 0;
        if (abs(gy) < 3.0) gy = 0;

        int rotX = (int)(-gz * 3.0f);
        int rotY = (int)(gy * 3.0f);

        if (rotX != 0 || rotY != 0) {
          char msg[32];
          snprintf(msg, sizeof(msg), "ROT %d %d\n", rotX, rotY);
          bleSend(msg);
        }
      }
    }
    else if (id == 0x51) {
      // Accelerometer — send linear acceleration while armed
      if (armed && deviceConnected) {
        int16_t axRaw = toInt16(data[0], data[1]);
        int16_t ayRaw = toInt16(data[2], data[3]);
        int16_t azRaw = toInt16(data[4], data[5]);
        // Convert: raw / 32768 * 16g, send as hundredths of g
        int ax = (int)(axRaw / 32768.0f * 16.0f * 100);
        int ay = (int)(ayRaw / 32768.0f * 16.0f * 100);
        int az = (int)(azRaw / 32768.0f * 16.0f * 100);
        char msg[48];
        snprintf(msg, sizeof(msg), "ACC %d %d %d\n", ax, ay, az);
        bleSend(msg);
      }
    }
    else if (id == 0x53) {
      // Angle — absolute orientation from IMU's 9-axis Kalman fusion
      g_roll  = angleToDeg(toInt16(data[0], data[1]));
      g_pitch = angleToDeg(toInt16(data[2], data[3]));
      g_yaw   = angleToDeg(toInt16(data[4], data[5]));
    }
  }

  // Send orientation at 10 Hz (independent of button state)
  if (millis() - lastOriSend >= ORI_INTERVAL) {
    if (deviceConnected) {
      char msg[48];
      snprintf(msg, sizeof(msg), "ORI %ld %ld %ld\n",
               lroundf(g_roll * 10), lroundf(g_pitch * 10), lroundf(g_yaw * 10));
      bleSend(msg);
    }
    lastOriSend = millis();
  }
}
