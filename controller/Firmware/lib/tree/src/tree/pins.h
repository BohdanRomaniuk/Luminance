#pragma once

#include <cstdint>

// Which pins of a classic ESP32 may be chosen for the data line of the LED string. Left out:
//   0, 2        the BOOT button and the blue LED (config.h); 0 and 2 also decide at power-up
//               whether the chip starts or waits for new firmware
//   1, 3        the USB cable (serial port)
//   6 to 11     the flash memory the firmware is stored in
//   12          a HIGH level at power-up makes the chip choose the wrong flash voltage
//   34 to 39    they can only read, not send
namespace tree {

extern const uint8_t kLedPins[];
extern const uint8_t kLedPinCount;

bool ledPinAllowed(int32_t pin);

}  // namespace tree
