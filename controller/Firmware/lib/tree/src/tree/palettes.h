#pragma once

#include <cstdint>

#include "tree/color.h"

namespace tree {

// Sets of colours that can be chosen for most effects. The number is stored with the
// settings of an effect, so a new palette goes at the end.
enum class PaletteId : uint8_t {
  Rainbow,
  Party,       // purple, pink, red and gold
  Christmas,   // red, gold, green and warm white
  CandyCane,   // red and warm white
  Emerald,     // the greens of a fir tree
  Sunset,      // red, orange, violet and blue
  PinkSplash,  // red, pink and magenta
  Landscape,   // grass green, white and sky blue
  Lagoon,      // blue, cyan and yellow-green
  Violet,      // pink, violet and teal
  Northern,    // the greens, teal and violet of northern lights
  Frost,       // deep blue, ice and white
  Fire,        // black, red, orange and pale yellow
  Candle,      // amber to warm white
  BlueYellow,  // the flag of Ukraine
  Count
};
constexpr uint8_t kPaletteCount = uint8_t(PaletteId::Count);

struct PaletteInfo {
  const char* key;
  const char* name;
};
const PaletteInfo& paletteInfo(PaletteId id);

// The colour at `at` between 0 (one end of the palette) and 1 (the other end).
Color paletteAt(PaletteId id, float at);

// Round and round: whole numbers of `at` all give the same colour, with no jump anywhere. A
// palette whose two ends do not match is run through forwards and then backwards.
Color paletteCycle(PaletteId id, float at);

}  // namespace tree
