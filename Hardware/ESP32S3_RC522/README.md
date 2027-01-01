# One RC522 RFID reader with an ESP32-S3 and the Unity prototype

## Wiring three RC522 readers

The GPIO numbers below are the wiring plan discussed for your ESP32-S3. They are **GPIO names, not physical header pin numbers**. ESP32-S3 dev boards differ; match the printed GPIO labels and board pinout before connecting. The exact board model is not in the earlier parts list, so do not infer the header position from this table.

| RC522 pin | Reader 1 | Reader 2 | Reader 3 | ESP32-S3 |
| --- | --- | --- | --- | --- |
| SDA / SS | SDA | SDA | SDA | GPIO10 / GPIO9 / GPIO8, respectively |
| SCK | SCK | SCK | SCK | GPIO12, shared |
| MOSI | MOSI | MOSI | MOSI | GPIO11, shared |
| MISO | MISO | MISO | MISO | GPIO13, shared |
| RST | RST | RST | RST | GPIO14, shared |
| 3.3V / VCC | 3.3V | 3.3V | 3.3V | 3V3 rail, shared |
| GND | GND | GND | GND | GND rail, shared |
| IRQ | leave open | leave open | leave open | not used |

```text
ESP32-S3 GPIOs                  Three RC522 readers
┌───────────────────────────┐    ┌────────────┐
│ GPIO10 ────────────────────────│ R1 SDA/SS  │
│ GPIO9  ────────────────────────│ R2 SDA/SS  │
│ GPIO8  ────────────────────────│ R3 SDA/SS  │
│ GPIO12 ───────────┬────────────│ all SCK    │
│ GPIO11 ───────────┼────────────│ all MOSI   │
│ GPIO13 ───────────┼────────────│ all MISO   │
│ GPIO14 ───────────┼────────────│ all RST    │
│ 3V3 ──────────────┼────────────│ all 3.3V   │
│ GND ──────────────┴────────────│ all GND    │
└───────────────────────────┘    └────────────┘
```

Wire with USB unplugged. Keep the SPI leads short. `SDA` on each reader is its own chip-select (SS), not I²C SDA. GPIO10, GPIO9, and GPIO8 must each go to only the matching reader's SDA/SS pin. The other SPI, reset, power, and ground connections are shared by all three. RC522 boards are 3.3 V logic; never connect them to 5 V. Check that the board's 3.3 V rail can supply all three reader modules. Do not connect an external supply while USB is powering the board unless you know the board's power-input design.

## Arduino firmware

1. Install the Arduino IDE and add Espressif's ESP32 board package using its Boards Manager instructions.
2. Install **MFRC522** by Miguel Balboa from Library Manager.
3. Open `Hardware/RfidReadersThree/RfidReadersThree.ino`. Select your exact ESP32-S3 board if listed; otherwise `ESP32S3 Dev Module` is the generic option.
4. In Tools, set **USB CDC On Boot** to **Enabled** when using the board's native USB serial connection. Select the board's upload mode/port as appropriate.
5. Upload. Open Serial Monitor at **115200 baud**. A responding reader prints `R1,READY,VERSION,...`, `R2,READY,VERSION,...`, or `R3,READY,VERSION,...`; a reader that fails SPI detection prints `R#,ERROR,VERSION,...`. A tag on reader 1 produces `R1,UID,<hex>`; removal produces `R1,EMPTY`. Readers 2 and 3 use the corresponding `R2` and `R3` prefixes. Close Serial Monitor before Unity opens the port.

The UID is an identifier, not a secret or proof of identity. This prototype only uses the fact that a tag was presented; it does not authenticate tags.

## Unity connection

The three-reader sketch outputs newline-delimited events prefixed by reader ID, such as `R2,UID,04A1B2C3`, while a tag is on reader 2, followed by `R2,EMPTY` after removal. The Unity bridge matches UIDs against **Tag Mappings**, allows one active block per reader, and removes that reader's block on its `EMPTY` event. WASD steers the block from the most recently scanned reader. The tag UID `B62D9826` is prefilled as block 1; add one mapping row for each other tag.

1. Let Unity compile the new scripts.
2. In each level scene, select the Player object. Add **RfidSerialBridge** as a component alongside **AlternativeControllerPrototype** (or add it to a shared Player prefab if the levels use one).
3. Set **Port Name** to the ESP32's COM port (for example `COM6`) and assign the controller if Unity did not auto-fill it.
4. In **Tag Mappings**, set each tag UID and block number. Block numbers are `1 = I`, `2 = O`, `3 = T`, `4 = J`, `5 = L`, `6 = S`, and `7 = Z`. To add rows, increase the array size and enter the UID shown by the ESP32 (for example `B62D9826`).
5. Close Arduino Serial Monitor, enter Play mode, and present mapped tags on any of the three readers. Each reader can hold one block, for up to three active blocks. Remove a tag to remove its corresponding block.
6. Watch the Unity Console for `RFID reader R1/R2/R3 is ready` and tag messages. If opening the port fails, check Device Manager/Arduino IDE for the correct COM number and make sure another app is not using it.

Each reader only detects tags within its antenna field. The three readers share an SPI bus and are polled one at a time; the sketch turns on only the reader being polled to reduce antenna interference. Each needs its own SS GPIO. Verify that GPIO8, GPIO9, and GPIO10 are available on your specific board before wiring.
