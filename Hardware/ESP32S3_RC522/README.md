# Two RFID scanners and a joystick (ESP32-S3)

This setup uses scanner 1 to add one block per mapped tag, scanner 2 to remove the mapped block, and a KY-023-style analog joystick to move/rotate the newest falling block in Unity.

## Wiring

These are GPIO names, not physical header positions. Confirm the printed GPIO labels on your ESP32-S3 board before wiring.

| Module pin | ESP32-S3 GPIO / rail | Notes |
| --- | --- | --- |
| Scanner 1 SDA / SS | GPIO10 | Add scanner; separate chip select |
| Scanner 2 SDA / SS | GPIO9 | Remove scanner; separate chip select |
| Both readers SCK | GPIO12 | Shared SPI clock |
| Both readers MOSI | GPIO11 | Shared, ESP32 to readers |
| Both readers MISO | GPIO13 | Shared, readers to ESP32 |
| Both readers RST | GPIO14 | Shared reset, held high by firmware |
| Both readers VCC | 3V3 | Never use 5V for RC522 modules |
| Both readers GND | GND | Common ground |
| Joystick VRX | GPIO4 | ADC input |
| Joystick VRY | GPIO5 | ADC input |
| Joystick SW | GPIO6 | Push switch; active low |
| Joystick VCC | 3V3 | For the KY-023 from your earlier parts list |
| Joystick GND | GND | Same common ground |

```text
ESP32-S3                       RC522 Add       RC522 Remove      KY-023 joystick
┌───────────────────────┐      ┌─────────┐     ┌─────────┐       ┌─────────────┐
│ GPIO10 ──────────────────────│ SDA/SS  │     │         │       │             │
│ GPIO9  ──────────────────────│         │─────│ SDA/SS  │       │             │
│ GPIO12 ──────────────────────│ SCK     │─────│ SCK     │       │             │
│ GPIO11 ──────────────────────│ MOSI    │─────│ MOSI    │       │             │
│ GPIO13 ──────────────────────│ MISO    │─────│ MISO    │       │             │
│ GPIO14 ──────────────────────│ RST     │─────│ RST     │       │             │
│ GPIO4  ────────────────────────────────────────────────────────│ VRX         │
│ GPIO5  ────────────────────────────────────────────────────────│ VRY         │
│ GPIO6  ────────────────────────────────────────────────────────│ SW          │
│ 3V3   ───────────────────────│ VCC     │─────│ VCC     │───────│ VCC         │
│ GND   ───────────────────────│ GND     │─────│ GND     │───────│ GND         │
└───────────────────────┘      └─────────┘     └─────────┘       └─────────────┘
```

For the KY-023, power it from **3.3V**. Do not connect a 5V joystick output to ESP32 GPIO. ESP32-S3 GPIO4 and GPIO5 are ADC inputs, and the ESP32-S3 datasheet sets a 3.6V absolute maximum for input power pins; keep joystick outputs within the ESP32's 3.3V logic range. If your joystick is a different module that requires 5V, check its output circuit or use appropriate level shifting before connecting VRX, VRY, or SW. ([ESP32-S3 GPIO reference](https://docs.espressif.com/projects/esp-idf/en/v5.2/esp32s3/api-reference/peripherals/gpio.html), [ESP32-S3 datasheet](https://documentation.espressif.com/esp32-s3_datasheet_en.pdf))

Wire with USB unplugged. RC522 `SDA` is SPI chip select, not I2C. Keep the SPI wires short, share ground across every module, and keep the two SDA/SS wires separate.

## Arduino firmware

1. Install Espressif's ESP32 board package and the **MFRC522** library.
2. Open `Hardware/RfidTwoAndJoystick/RfidTwoAndJoystick.ino`.
3. Select your exact ESP32-S3 board, set **USB CDC On Boot** as appropriate for the board, and upload.
4. At **115200 baud**, Serial Monitor should show `R1,READY,VERSION,...` and `R2,READY,VERSION,...`. A reader showing `ERROR` did not respond on SPI; fix that before testing tags.
5. With Serial Monitor connected, the sketch prints reader status and RFID events, but no joystick movement. The Unity bridge sends `JOY,ON` when it opens the port; after that, the ESP32 sends `J,x,y,pressed` only when an axis changes by at least 24 counts or the joystick switch changes state. Close Serial Monitor before Unity opens the COM port.

## Unity setup

1. Let Unity compile `RfidSerialBridge.cs` and `AlternativeControllerPrototype.cs`.
2. Add **RfidSerialBridge** to the Player in each level, or add it to the shared Player prefab.
3. Set **Port Name** to the ESP32 COM port (for example `COM7`). In **Tag Mappings**, enter each tag UID and desired block number (`1 = I`, `2 = O`, `3 = T`, `4 = J`, `5 = L`, `6 = S`, `7 = Z`). The known UID `B62D9826` is mapped to block 1 by default.
4. Keep **Joystick Center X/Y** at 2048 initially. If the block drifts while the stick is centered, adjust these center values in the Inspector until it stops. Toggle **Invert Joystick Y** if pushing forward moves down.
5. Close Serial Monitor and enter Play mode. Scanner 1 adds a mapped block only if that shape is not already on screen. Removing its tag leaves the block in the game. Scanner 2 removes the block that matches its mapped UID; scanning a block that is not present does nothing. The joystick moves the newest falling block; pressing the joystick rotates it when the rotation fits without a collider overlap.
