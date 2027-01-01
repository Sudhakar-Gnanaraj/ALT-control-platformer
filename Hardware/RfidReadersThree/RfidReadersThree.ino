#include <SPI.h>
#include <MFRC522.h>

// GPIO numbers, not physical header positions. Verify against your ESP32-S3 board.
constexpr uint8_t R1_SS = 10;
constexpr uint8_t R2_SS = 9;
constexpr uint8_t R3_SS = 8;
constexpr uint8_t RST_PIN = 14; // Shared reset line; kept high after startup.
constexpr uint8_t SCK_PIN = 12;
constexpr uint8_t MOSI_PIN = 11;
constexpr uint8_t MISO_PIN = 13;

// Use the shared physical RST wire as a held-high line. Each chip is reset over SPI,
// so initializing one reader does not reset the readers initialized before it.
MFRC522 reader1(R1_SS, MFRC522::UNUSED_PIN);
MFRC522 reader2(R2_SS, MFRC522::UNUSED_PIN);
MFRC522 reader3(R3_SS, MFRC522::UNUSED_PIN);
MFRC522* readers[] = { &reader1, &reader2, &reader3 };
const uint8_t selectPins[] = { R1_SS, R2_SS, R3_SS };

String lastUid[3];
bool tagPresent[3] = { false, false, false };
uint32_t lastReadAt[3] = { 0, 0, 0 };
uint32_t lastPollAt[3] = { 0, 0, 0 };
bool readerReady[3] = { false, false, false };
constexpr uint32_t LOST_TAG_MS = 350;
constexpr uint32_t POLL_INTERVAL_MS = 60;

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

  for (uint8_t i = 0; i < 3; ++i) {
    pinMode(selectPins[i], OUTPUT);
    digitalWrite(selectPins[i], HIGH); // Keep every SPI reader deselected.
  }
  pinMode(RST_PIN, OUTPUT);
  digitalWrite(RST_PIN, HIGH);
  SPI.begin(SCK_PIN, MISO_PIN, MOSI_PIN, R1_SS);

  for (uint8_t i = 0; i < 3; ++i) {
    readers[i]->PCD_Init();
    delay(50);
    byte version = readers[i]->PCD_ReadRegister(MFRC522::VersionReg);
    readerReady[i] = version == 0x88 || version == 0x90 || version == 0x91 || version == 0x92;
    printReaderPrefix(i);
    Serial.print(readerReady[i] ? "READY,VERSION,0x" : "ERROR,VERSION,0x");
    if (version < 0x10) Serial.print('0');
    Serial.println(version, HEX);
  }
  for (uint8_t i = 0; i < 3; ++i)
    if (readerReady[i]) readers[i]->PCD_AntennaOff();
}

void pollReader(uint8_t index, uint32_t now) {
  MFRC522& reader = *readers[index];
  reader.PCD_AntennaOn(); // Only one reader's RF field is active at a time.
  delay(5); // Let a passive tag power up before sending WUPA.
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

void loop() {
  uint32_t now = millis();
  for (uint8_t i = 0; i < 3; ++i) {
    if (readerReady[i] && now - lastPollAt[i] >= POLL_INTERVAL_MS) {
      lastPollAt[i] = now;
      pollReader(i, now);
      now = millis();
    }
  }
}
