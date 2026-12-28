#pragma once

#include <cstddef>
#include <cstdint>

#include "tree/effects.h"

namespace tree {

// One effect as it runs: which one, how it is set, and how far it has come.
struct Look {
  EffectId effect = EffectId::Solid;
  const int32_t* param = nullptr;
  const char* text = "";
  const Film* film = nullptr;
  float t = 0.0f;           // its effect clock
  uint32_t seed = 0;
  float brightness = 0.0f;  // 0..1
};

// Turns effects into the bytes for the string: 3 for each LED, red, green, blue.
class Renderer {
 public:
  void draw(const LedMap& map, const Look& look, uint8_t* rgb);

  // One look blending into another: `blend` 0 shows only `from`, 1 only `to`.
  void draw(const LedMap& map, const Look& from, const Look& to, float blend, uint8_t* rgb);

 private:
  Scene from_, to_;
};

// A colour value as a byte. A wanted value of 19.5 cannot be sent to the string, but half of
// the LEDs at 19 and half at 20 looks the same from a step away; each LED has a fixed
// threshold of its own for that, so nothing flickers.
uint8_t toByte(float value, uint16_t led);

// How much current the string draws, for keeping it inside what the power supply can give.
struct PowerModel {
  float supplyMa = 3000.0f;     // what the power supply may deliver in total
  float controllerMa = 150.0f;  // share of that used by the ESP32 itself
  float ledIdleMa = 1.0f;       // one LED showing black
  float ledFullMa = 55.0f;      // extra draw of one LED showing full white
};

// Keeps every picture inside the power supply. What does not fit is dimmed at once; the
// brightness then comes back slowly, so an effect that needs much current now and then does
// not pump.
class PowerLimiter {
 public:
  // The share of the wanted brightness to draw the next picture with.
  float share() const { return share_; }

  // Check the picture that was drawn with share() and dim it if it needs too much.
  void limit(uint8_t* rgb, size_t leds, const PowerModel& model, uint32_t elapsedMs);

  float estimatedMa() const { return estimatedMa_; }  // of the picture as it is shown
  bool limited() const { return share_ < 0.99f; }

 private:
  float share_ = 1.0f;
  float estimatedMa_ = 0.0f;
};

// The highest value (0..255) at which all LEDs together may show one of the three colours:
// the brightness of the scan pictures, which must not be dimmed one by one.
uint8_t safeLevel(uint16_t leds, const PowerModel& model);

}  // namespace tree
