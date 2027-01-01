#include <SPI.h>
#include <MFRC522.h>

// ESP32-S3 GPIO numbers (not header-pin positions). Confirm your dev-board pinout.
constexpr uint8_t RFID_SS   = 10;  // RC522 SDA / SS (SPI chip select)
constexpr uint8_t RFID_SCK  = 12;
constexpr uint8_t RFID_MOSI = 11;
constexpr uint8_t RFID_MISO = 13;
constexpr uint8_t RFID_RST  = 14;

MFRC522 reader(RFID_SS, RFID_RST);
String lastUid;
bool tagPresent = false;
uint32_t lastSuccessfulReadMs = 0;
constexpr uint32_t LOST_TAG_MS = 350;
constexpr uint32_t POLL_INTERVAL_MS = 60;
uint32_t lastPollMs = 0;

String uidToHex(const MFRC522::Uid& uid) {
  String result;
  for (byte i = 0; i < uid.size; ++i) {
    if (uid.uidByte[i] < 0x10) result += '0';
    result += String(uid.uidByte[i], HEX);
  }
  result.toUpperCase();
  return result;
}

void setup() {
  Serial.begin(115200);
  delay(300);
  SPI.begin(RFID_SCK, RFID_MISO, RFID_MOSI, RFID_SS);
  reader.PCD_Init();
  delay(50);
  Serial.println("R1,READY");
  byte version = reader.PCD_ReadRegister(MFRC522::VersionReg);
  Serial.print("R1,READER_VERSION,0x");
  if (version < 0x10) Serial.print('0');
  Serial.println(version, HEX);
}

void loop() {
  const uint32_t now = millis();
  if (now - lastPollMs < POLL_INTERVAL_MS) return;
  lastPollMs = now;

  byte atqa[2];
  byte atqaSize = sizeof(atqa);
  MFRC522::StatusCode status = reader.PICC_WakeupA(atqa, &atqaSize);
  if (status == MFRC522::STATUS_OK || status == MFRC522::STATUS_COLLISION) {
    if (reader.PICC_Select(&reader.uid) == MFRC522::STATUS_OK) {
      String uid = uidToHex(reader.uid);
      lastSuccessfulReadMs = now;
      if (!tagPresent || uid != lastUid) {
        Serial.print("R1,UID,");
        Serial.println(uid);
        lastUid = uid;
        tagPresent = true;
      }
      reader.PICC_HaltA();
      reader.PCD_StopCrypto1();
    }
  }

  if (tagPresent && now - lastSuccessfulReadMs >= LOST_TAG_MS) {
    Serial.println("R1,EMPTY");
    tagPresent = false;
    lastUid = "";
  }
}
