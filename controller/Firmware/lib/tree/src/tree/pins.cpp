#include "tree/pins.h"

namespace tree {

const uint8_t kLedPins[] = {4, 5, 13, 14, 15, 16, 17, 18, 19, 21, 22, 23, 25, 26, 27, 32, 33};
const uint8_t kLedPinCount = sizeof(kLedPins);

bool ledPinAllowed(int32_t pin) {
  for (const uint8_t allowed : kLedPins) {
    if (allowed == pin) return true;
  }
  return false;
}

}  // namespace tree
