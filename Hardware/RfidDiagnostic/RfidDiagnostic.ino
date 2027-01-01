#include <SPI.h>
#include <MFRC522.h>

constexpr byte SS_PIN = 10;
constexpr byte RST_PIN = 14;
constexpr byte SCK_PIN = 12;
constexpr byte MISO_PIN = 13;
constexpr byte MOSI_PIN = 11;

MFRC522 reader(SS_PIN, RST_PIN);
uint32_t lastWaitingMessage = 0;

void setup() {
  Serial.begin(115200);
  delay(1500); // Allow the USB serial monitor to reconnect after reset.
  SPI.begin(SCK_PIN, MISO_PIN, MOSI_PIN, SS_PIN);
  reader.PCD_Init();
  delay(50);

  byte version = reader.PCD_ReadRegister(MFRC522::VersionReg);
  Serial.println("R1,DIAGNOSTIC_STARTED");
  Serial.print("R1,READER_VERSION,0x");
  if (version < 0x10) Serial.print('0');
  Serial.println(version, HEX);
  Serial.println("R1,WAITING_FOR_TAG");
}

void loop() {
  if (reader.PICC_IsNewCardPresent() && reader.PICC_ReadCardSerial()) {
    Serial.print("R1,UID,");
    for (byte i = 0; i < reader.uid.size; ++i) {
      if (reader.uid.uidByte[i] < 0x10) Serial.print('0');
      Serial.print(reader.uid.uidByte[i], HEX);
    }
    Serial.println();
    reader.PICC_HaltA();
    reader.PCD_StopCrypto1();
    delay(300);
  }

  if (millis() - lastWaitingMessage >= 2000) {
    lastWaitingMessage = millis();
    Serial.println("R1,WAITING_FOR_TAG");
  }
}
