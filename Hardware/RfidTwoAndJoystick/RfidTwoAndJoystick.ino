#include <SPI.h>
#include <MFRC522.h>

// GPIO numbers, not physical header positions. Verify against your ESP32-S3 board.
constexpr uint8_t R1_SS = 10;       // Scanner 1: add block
constexpr uint8_t R2_SS = 9;        // Scanner 2: remove block
constexpr uint8_t RST_PIN = 14;     // Shared reset, held high
constexpr uint8_t SCK_PIN = 12;
constexpr uint8_t MOSI_PIN = 11;
constexpr uint8_t MISO_PIN = 13;
constexpr uint8_t JOYSTICK_X_PIN = 4; // KY-023 VRX, ADC
constexpr uint8_t JOYSTICK_Y_PIN = 5; // KY-023 VRY, ADC
constexpr uint8_t JOYSTICK_SW_PIN = 6; // KY-023 SW, active low

MFRC522 addReader(R1_SS, MFRC522::UNUSED_PIN);
MFRC522 removeReader(R2_SS, MFRC522::UNUSED_PIN);
MFRC522* readers[] = { &addReader, &removeReader };
const uint8_t selectPins[] = { R1_SS, R2_SS };

String lastUid[2];
bool tagPresent[2] = { false, false };
bool readerReady[2] = { false, false };
uint32_t lastReadAt[2] = { 0, 0 };
uint32_t lastPollAt[2] = { 0, 0 };
int lastJoystickX = -1;
int lastJoystickY = -1;
int lastJoystickPressed = -1;
bool joystickOutputEnabled = false;
String serialCommandBuffer;
constexpr uint32_t LOST_TAG_MS = 350;
constexpr uint32_t RFID_POLL_INTERVAL_MS = 60;
constexpr int JOYSTICK_CHANGE_THRESHOLD = 24;

String uidToHex(const MFRC522::Uid& uid) {
  String result;
  for (byte i = 0; i < uid.size; ++i) {
    if (uid.uidByte[i] < 0x10) result += '0';
    result += String(uid.uidByte[i], HEX);
  }
  result.toUpperCase();
  return result;
}

void printReaderPrefix(uint8_t index) {
  Serial.print('R');
  Serial.print(index + 1);
  Serial.print(',');
}

void setup() {
  Serial.begin(115200);
  delay(500);
  analogReadResolution(12);
  pinMode(JOYSTICK_SW_PIN, INPUT_PULLUP);

  for (uint8_t i = 0; i < 2; ++i) {
    pinMode(selectPins[i], OUTPUT);
    digitalWrite(selectPins[i], HIGH);
  }
  pinMode(RST_PIN, OUTPUT);
  digitalWrite(RST_PIN, HIGH);
  SPI.begin(SCK_PIN, MISO_PIN, MOSI_PIN, R1_SS);

  for (uint8_t i = 0; i < 2; ++i) {
    readers[i]->PCD_Init();
    delay(50);
    byte version = readers[i]->PCD_ReadRegister(MFRC522::VersionReg);
    readerReady[i] = version == 0x88 || version == 0x90 || version == 0x91 || version == 0x92;
    printReaderPrefix(i);
    Serial.print(readerReady[i] ? "READY,VERSION,0x" : "ERROR,VERSION,0x");
    if (version < 0x10) Serial.print('0');
    Serial.println(version, HEX);
  }
  for (uint8_t i = 0; i < 2; ++i)
    if (readerReady[i]) readers[i]->PCD_AntennaOff();
}

void pollReader(uint8_t index, uint32_t now) {
  MFRC522& reader = *readers[index];
  reader.PCD_AntennaOn();
  delay(5); // Give a passive tag time to power up before WUPA.

  byte atqa[2];
  byte atqaSize = sizeof(atqa);
  MFRC522::StatusCode status = reader.PICC_WakeupA(atqa, &atqaSize);
  if (status == MFRC522::STATUS_OK || status == MFRC522::STATUS_COLLISION) {
    if (reader.PICC_Select(&reader.uid) == MFRC522::STATUS_OK) {
      String uid = uidToHex(reader.uid);
      lastReadAt[index] = now;
      if (!tagPresent[index] || uid != lastUid[index]) {
        printReaderPrefix(index);
        Serial.print("UID,");
        Serial.println(uid);
        lastUid[index] = uid;
        tagPresent[index] = true;
      }
      reader.PICC_HaltA();
      reader.PCD_StopCrypto1();
    }
  }

  if (tagPresent[index] && now - lastReadAt[index] >= LOST_TAG_MS) {
    printReaderPrefix(index);
    Serial.println("EMPTY");
    tagPresent[index] = false;
    lastUid[index] = "";
  }
  reader.PCD_AntennaOff();
}

void sendJoystick() {
  if (!joystickOutputEnabled) return;
  int x = analogRead(JOYSTICK_X_PIN);
  int y = analogRead(JOYSTICK_Y_PIN);
  int pressed = digitalRead(JOYSTICK_SW_PIN) == LOW ? 1 : 0;
  bool axisChanged = lastJoystickX < 0 || abs(x - lastJoystickX) >= JOYSTICK_CHANGE_THRESHOLD ||
                     abs(y - lastJoystickY) >= JOYSTICK_CHANGE_THRESHOLD;
  bool buttonChanged = pressed != lastJoystickPressed;
  if (!axisChanged && !buttonChanged) return;

  lastJoystickX = x;
  lastJoystickY = y;
  lastJoystickPressed = pressed;
  Serial.print("J,");
  Serial.print(x);
  Serial.print(',');
  Serial.print(y);
  Serial.print(',');
  Serial.println(pressed);
}

void readSerialCommands() {
  while (Serial.available() > 0) {
    char c = static_cast<char>(Serial.read());
    if (c == '\n') {
      serialCommandBuffer.trim();
      if (serialCommandBuffer == "JOY,ON") {
        joystickOutputEnabled = true;
        Serial.println("CTRL,READY");
      }
      serialCommandBuffer = "";
    } else if (c != '\r' && serialCommandBuffer.length() < 32) {
      serialCommandBuffer += c;
    }
  }
}

void loop() {
  readSerialCommands();
  uint32_t now = millis();
  for (uint8_t i = 0; i < 2; ++i) {
    if (readerReady[i] && now - lastPollAt[i] >= RFID_POLL_INTERVAL_MS) {
      lastPollAt[i] = now;
      pollReader(i, now);
      now = millis();
    }
  }

  // Unity enables joystick telemetry with JOY,ON. Serial Monitor stays clear
  // of joystick movement unless a client explicitly requests these updates.
  sendJoystick();
}
