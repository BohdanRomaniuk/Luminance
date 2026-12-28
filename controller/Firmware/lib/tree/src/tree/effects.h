#pragma once

#include <cstddef>
#include <cstdint>

#include "tree/color.h"
#include "tree/film.h"
#include "tree/font.h"
#include "tree/led_map.h"
#include "tree/palettes.h"

namespace tree {

// What the tree can show. The number is stored as a setting, so a new effect goes at the end.
enum class EffectId : uint8_t {
  Solid,          // one colour, breathing if wanted
  Gradient,       // a palette spread over the tree
  Flag,           // two or three stripes, waving
  CandyCane,      // stripes winding round the tree
  RainbowSpiral,  // the same with all the colours of a palette
  DoubleHelix,    // two windings turning against each other
  Lighthouse,     // a beam of light going round
  ColorWaves,     // colours and brightness flowing up the tree
  ColorWipe,      // one colour after the other wipes across the tree
  RisingRings,    // rings climbing the tree
  Ripples,        // spheres of light growing from random places
  SweepingPlane,  // a colour front crossing the tree in a new direction each time
  Snowfall,       // white flakes sinking round the tree
  MeteorShower,   // falling stars with tails
  Fire,           // flames from the bottom
  Aurora,         // slowly moving curtains of light
  Lava,           // patches of colour drifting through the tree
  Twinkle,        // coloured bulbs glowing up and fading away
  Glitter,        // sparks over a dim background
  Fireworks,      // rockets bursting into spheres
  Picture,        // a simple picture on the front, round the tree or turning
  Text,           // a text running over the tree
  Film,           // a picture of the user's own, still or moving
  Count
};
constexpr uint8_t kEffectCount = uint8_t(EffectId::Count);

// One slider, switch or colour field of an effect. All values are whole numbers; that keeps
// storing, checking and sending them to one small piece of code.
enum class ParamKind : uint8_t {
  Range,    // a number from `lowest` to `highest`; `extra` is the unit
  Choice,   // one of the words in `extra`, separated by |
  Color,    // 0xRRGGBB
  Palette,  // PaletteId
};
struct ParamInfo {
  const char* key;
  const char* name;
  ParamKind kind;
  int32_t lowest;
  int32_t highest;
  int32_t initial;
  const char* extra;
};
constexpr uint8_t kMaxParams = 8;

struct EffectInfo {
  const char* key;
  const char* name;
  const char* group;  // heading in the lists: Colours, Turning, Moving, Nature, Sparkle, Pictures
  uint8_t dims;       // the least a map must offer for it (TreeShape::dims); below that it is only a rough guess
  const ParamInfo* params;
  uint8_t paramCount;
};
const EffectInfo& effectInfo(EffectId id);

// Effect with the given key, or EffectId::Count if there is none.
EffectId effectByKey(const char* key);

// `value` pulled into the range of a parameter.
int32_t limitParam(const ParamInfo& info, int32_t value);

// The values of an effect's parameters, in the order of EffectInfo::params.
struct ParamValues {
  int32_t value[kMaxParams] = {};
};
ParamValues initialParams(EffectId id);

// How fast the effect clock runs: 1 is one second per second, 0 stands still, below 0
// backwards. This is what the speed slider does, so moving it never makes a pattern jump.
float clockRate(EffectId id, const ParamValues& params);

// The effect clock runs in seconds and starts again from zero after this many seconds.
// Every effect is built so that the restart is invisible (a running text may jump).
constexpr double kEffectClockWrapS = 4096.0;

constexpr size_t kMaxTextBytes = 96;  // UTF-8, with the zero at the end
constexpr size_t kMaxTextColumns = 48 * kGlyphAdvance;

// Everything an effect needs to know about the picture it is drawing.
struct FrameInfo {
  float t = 0.0f;               // effect clock in seconds, 0 <= t < kEffectClockWrapS
  uint32_t seed = 0;            // differs from one run to the next, so no two runs look identical
  const LedMap* map = nullptr;  // the whole tree
  const int32_t* param = nullptr;
  const char* text = "";        // for the running text
  const Film* film = nullptr;   // the user's own picture; without one its place stays ground
};

// Which of the stored films the effect Film shows: the number of that parameter.
constexpr uint8_t kFilmSlotParam = 1;

// What an effect works out once per picture instead of once per LED. It follows from
// FrameInfo alone. There is no history: any picture can be drawn on its own, on the
// controller and in the preview of the app, and both show the same.
struct Scene {
  static constexpr uint8_t kMaxBalls = 32;
  struct Ball {
    float x, y, z;
    float size;  // reach of a ball, or radius of a growing sphere
    Color color;
  };
  float perRadius = 1.0f;  // 1 / radius of the tree at the bottom
  float k[8] = {};         // numbers of the effect, usually its parameters as fractions
  Color a{}, b{}, c{};
  PaletteId palette = PaletteId::Rainbow;
  uint8_t choice = 0;
  uint8_t balls = 0;
  Ball ball[kMaxBalls];
  uint8_t sides = 0;       // of a flat picture: from where it can be seen, and how far it has been
  float turned = 0.0f;     // turned round the trunk, in turns
  float turnedCos = 1.0f, turnedSin = 0.0f;
  Film::Moment moment;     // of a film
  uint16_t columns = 0;    // of the running text
  uint8_t column[kMaxTextColumns];
};
void prepareScene(EffectId id, const FrameInfo& frame, Scene& scene);

// Colour of one LED at full brightness.
Color effectColor(EffectId id, const FrameInfo& frame, const Scene& scene, const LedPos& led);

// The final test of a scan, easy to judge by eye: a band of light rises from the lowest LED to
// the highest and then goes once round the tree. `t` in seconds; starts again after kBandS.
constexpr float kBandS = 10.0f;
Color testBand(float t, const TreeShape& shape, const LedPos& led);

}  // namespace tree
