#pragma once

#include <cstdint>

#include "tree/settings.h"

// The LED string itself: WS2812B and the many LEDs that understand the same signal.
//
// The signal is sent by the SPI unit of the chip, which reads the finished bits from memory
// by itself (DMA). No program has to keep up with it, so neither Wi-Fi nor writing to the
// flash memory can disturb a picture on its way; that is what makes a string flicker.
namespace led {

// Get ready for a string of `leds` LEDs on this GPIO and switch all of them off. May be
// called again when the user has changed one of the three.
void use(uint8_t pin, uint16_t leds, tree::ColorOrder order);

// Send a picture: 3 bytes (red, green, blue) for each LED. Comes back while the picture is on
// its way (27 us for each LED); if the one before is still being sent, this waits for it.
void show(const uint8_t* rgb);

// Wait until the LEDs show the picture sent last.
void wait();

}  // namespace led
