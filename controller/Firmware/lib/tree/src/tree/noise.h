#pragma once

#include <cstdint>

namespace tree {

// The noise pattern repeats after this many units along each axis.
constexpr int kNoisePeriod = 256;

// Mixes the bits of a number: neighbouring inputs give unrelated outputs.
uint32_t hash32(uint32_t x);

// A random number in 0..1 (never 1) that belongs to `x`.
inline float chance(uint32_t x) { return float(hash32(x) >> 8) * (1.0f / 16777216.0f); }

// Rounds down without calling floor(), which is a slow library function on the ESP32.
inline int32_t floorInt(float x) {
  const int32_t i = int32_t(x);
  return x < float(i) ? i - 1 : i;
}

// The part of `x` behind the decimal point, counted from the whole number below it.
inline float wrap01(float x) { return x - float(floorInt(x)); }

// Smooth random value in 0..1 that changes gradually with x, y and z. Neighbouring whole
// numbers get unrelated values; everything in between is blended. `seed` selects a
// different pattern.
//
// Taken at the place of an LED in space, a pattern closes round the tree by itself. Noise
// over height and angle would show a seam down the back.
float noise3(float x, float y, float z, uint32_t seed);

}  // namespace tree
