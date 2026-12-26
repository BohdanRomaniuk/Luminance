// The effects are written to be read: one function works out what is the same for the whole
// picture (prepare...), another the colour of one LED from its position.
//
// Three rules keep them free of visible jumps:
//   - The effect clock starts again after 4096 s, so everything that repeats does so a whole
//     number of times in 4096 s. Patterns move by 1/2, 1/4, 1/8 ... of themselves per second,
//     noise moves in 1/16 steps (its period is 256).
//   - Anything that goes round the tree has a whole number of arms, so it closes at the back.
//   - Nothing is drawn finer than the gaps between the LEDs (TreeShape::spacing).
#pragma GCC optimize("O2")  // the ESP32 build asks for small code everywhere else

#include "tree/effects.h"

#include <cmath>
#include <cstring>

#include "tree/noise.h"

namespace tree {

namespace {

constexpr float kTau = 6.28318530718f;
constexpr float kPi = 3.14159265359f;
constexpr float kGolden = 0.61803399f;     // steps of this size through a palette never repeat soon
constexpr uint32_t kMixer = 0x9E3779B9u;   // spreads small numbers over all bits before hashing

// Repeating events (falls, bursts, ripples) are numbered. The numbers start again after
// `count`, which must be how often the event happens in one turn of the effect clock.
struct Cycle {
  uint32_t number;  // 0 .. count - 1
  float passed;     // share of the event that has passed, 0..1
};
Cycle cycleAt(float phase, uint32_t count) {
  const int32_t whole = floorInt(phase);
  return {uint32_t(whole + int32_t(count)) % count, phase - float(whole)};
}

// 1 inside a stripe, 0 outside. `q` counts stripes, `half` is half the width of one and
// `perSoft` one over the width of its soft edge, all as shares of the distance between two.
inline float stripe(float q, float half, float perSoft) {
  return smoothstep((half - std::fabs(wrap01(q) - 0.5f)) * perSoft + 0.5f);
}

inline float percent(int32_t value) { return float(value) * 0.01f; }

inline float distance2(const LedPos& p, const Scene::Ball& b) {
  const float dx = p.x - b.x, dy = p.y - b.y, dz = p.z - b.z;
  return dx * dx + dy * dy + dz * dz;
}

// An LED with a usable position, picked by a random number.
const LedPos& pickLed(const LedMap& map, uint32_t dice, float lowest) {
  const uint16_t leds = map.leds() > 0 ? map.leds() : 1;
  for (uint32_t i = 0; i < 12; ++i) {
    const LedPos& led = map[uint16_t(hash32(dice + i * kMixer) % leds)];
    if ((led.flags & (kUnknown | kOff)) == 0 && led.y >= lowest) return led;
  }
  return map[uint16_t(dice % leds)];
}

// ---------------------------------------------------------------- colours

constexpr ParamInfo kSpeedBothWays = {"speed", "Speed", ParamKind::Range, -300, 300, 100, "%"};
constexpr ParamInfo kSpeed = {"speed", "Speed", ParamKind::Range, 10, 300, 100, "%"};

constexpr ParamInfo kSolid[] = {kSpeed,
                                {"color", "Colour", ParamKind::Color, 0, 0xFFFFFF, 0xFFA550, ""},
                                {"breath", "Breathing", ParamKind::Range, 0, 100, 0, "%"}};
void prepareSolid(const FrameInfo& f, Scene& s) {
  const float down = 0.5f - 0.5f * std::cos(kTau * f.t * (1.0f / 8.0f));
  s.a = scale(fromHex(f.param[1]), 1.0f - 0.92f * percent(f.param[2]) * down);
}

constexpr ParamInfo kGradient[] = {
    {"speed", "Speed", ParamKind::Range, -300, 300, 50, "%"},
    {"palette", "Palette", ParamKind::Palette, 0, kPaletteCount - 1, int32_t(PaletteId::Sunset), ""},
    {"dir", "Direction", ParamKind::Choice, 0, 3, 0, "up|around|left to right|inside out"},
    {"spread", "Spread", ParamKind::Range, 10, 300, 60, "%"}};
void prepareGradient(const FrameInfo& f, Scene& s) {
  s.palette = PaletteId(f.param[1]);
  s.choice = uint8_t(f.param[2]);
  s.k[0] = percent(f.param[3]);
  s.k[1] = f.t * (1.0f / 16.0f);
}
Color gradient(const Scene& s, const LedPos& p) {
  float q = p.height;
  if (s.choice == 1) q = std::fabs(2.0f * p.turn - 1.0f);  // the same on the left and on the right: no seam
  if (s.choice == 2) q = 0.5f + 0.5f * p.x * s.perRadius;
  if (s.choice == 3) q = p.radius * s.perRadius;
  return paletteCycle(s.palette, q * s.k[0] - s.k[1]);
}

constexpr ParamInfo kFlag[] = {kSpeed,
                               {"c1", "Top", ParamKind::Color, 0, 0xFFFFFF, 0x0040DC, ""},
                               {"c2", "Second", ParamKind::Color, 0, 0xFFFFFF, 0xFFAA00, ""},
                               {"c3", "Third", ParamKind::Color, 0, 0xFFFFFF, 0xDC0014, ""},
                               {"bands", "Stripes", ParamKind::Range, 2, 3, 2, ""},
                               {"wave", "Waves", ParamKind::Range, 0, 100, 30, "%"}};
void prepareFlag(const FrameInfo& f, Scene& s) {
  s.a = fromHex(f.param[1]);
  s.b = fromHex(f.param[2]);
  s.c = fromHex(f.param[3]);
  s.k[0] = float(f.param[4]);
  s.k[1] = 0.12f * percent(f.param[5]);
  s.k[2] = f.t * (1.0f / 4.0f);
}
Color flag(const Scene& s, const LedPos& p) {
  const float y = p.y + s.k[1] * std::sin(kTau * (p.x * 0.9f - s.k[2]));
  const float q = (1.0f - y) * s.k[0];  // stripes from the top
  constexpr float kPerEdge = 1.0f / 0.12f;
  const Color top = mix(s.a, s.b, smoothstep((q - 1.0f) * kPerEdge + 0.5f));
  return s.k[0] > 2.5f ? mix(top, s.c, smoothstep((q - 2.0f) * kPerEdge + 0.5f)) : top;
}

// ---------------------------------------------------------------- turning

constexpr ParamInfo kCandyCane[] = {kSpeedBothWays,
                                    {"c1", "Stripe", ParamKind::Color, 0, 0xFFFFFF, 0xFF000C, ""},
                                    {"c2", "Ground", ParamKind::Color, 0, 0xFFFFFF, 0xFFBE82, ""},
                                    {"arms", "Stripes", ParamKind::Range, 1, 6, 1, ""},
                                    {"turns", "Turns", ParamKind::Range, 0, 80, 28, "/10"},
                                    {"width", "Width", ParamKind::Range, 10, 90, 50, "%"},
                                    {"soft", "Softness", ParamKind::Range, 2, 100, 16, "%"}};
void prepareCandyCane(const FrameInfo& f, Scene& s) {
  s.a = fromHex(f.param[1]);
  s.b = fromHex(f.param[2]);
  s.k[0] = float(f.param[3]);
  s.k[1] = float(f.param[4]) * 0.1f;
  s.k[2] = 0.5f * percent(f.param[5]);
  s.k[3] = 1.0f / percent(f.param[6]);
  s.k[4] = f.t * (1.0f / 8.0f);
}
Color candyCane(const Scene& s, const LedPos& p) {
  return mix(s.b, s.a, stripe(s.k[0] * p.turn + s.k[1] * p.height - s.k[4], s.k[2], s.k[3]));
}

constexpr ParamInfo kRainbowSpiral[] = {
    kSpeedBothWays,
    {"palette", "Palette", ParamKind::Palette, 0, kPaletteCount - 1, int32_t(PaletteId::Rainbow), ""},
    {"arms", "Arms", ParamKind::Range, 0, 4, 1, ""},
    {"turns", "Turns", ParamKind::Range, 0, 80, 12, "/10"}};
void prepareRainbowSpiral(const FrameInfo& f, Scene& s) {
  s.palette = PaletteId(f.param[1]);
  s.k[0] = float(f.param[2]);
  s.k[1] = float(f.param[3]) * 0.1f;
  s.k[2] = f.t * (1.0f / 8.0f);
}
Color rainbowSpiral(const Scene& s, const LedPos& p) {
  return paletteCycle(s.palette, s.k[0] * p.turn + s.k[1] * p.height - s.k[2]);
}

constexpr ParamInfo kDoubleHelix[] = {kSpeedBothWays,
                                      {"c1", "Climbing", ParamKind::Color, 0, 0xFFFFFF, 0xFF1400, ""},
                                      {"c2", "Sinking", ParamKind::Color, 0, 0xFFFFFF, 0x00B428, ""},
                                      {"ground", "Ground", ParamKind::Color, 0, 0xFFFFFF, 0x0A0602, ""},
                                      {"arms", "Arms", ParamKind::Range, 1, 4, 1, ""},
                                      {"turns", "Turns", ParamKind::Range, 5, 60, 20, "/10"},
                                      {"width", "Width", ParamKind::Range, 5, 80, 30, "%"}};
void prepareDoubleHelix(const FrameInfo& f, Scene& s) {
  s.a = fromHex(f.param[1]);
  s.b = fromHex(f.param[2]);
  s.c = fromHex(f.param[3]);
  s.k[0] = float(f.param[4]);
  s.k[1] = float(f.param[5]) * 0.1f;
  s.k[2] = 0.5f * percent(f.param[6]);
  s.k[3] = 1.0f / (s.k[2] + 0.03f);
  s.k[4] = f.t * (1.0f / 8.0f);
}
Color doubleHelix(const Scene& s, const LedPos& p) {
  const float around = s.k[0] * p.turn, up = s.k[1] * p.height;
  const float climbing = stripe(around + up - s.k[4], s.k[2], s.k[3]);
  const float sinking = stripe(around - up - s.k[4], s.k[2], s.k[3]);
  return add(s.c, add(scale(s.a, climbing), scale(s.b, sinking)));
}

constexpr ParamInfo kLighthouse[] = {kSpeedBothWays,
                                     {"color", "Beam", ParamKind::Color, 0, 0xFFFFFF, 0xFFC878, ""},
                                     {"ground", "Ground", ParamKind::Color, 0, 0xFFFFFF, 0x040A20, ""},
                                     {"beams", "Beams", ParamKind::Range, 1, 4, 1, ""},
                                     {"tail", "Tail", ParamKind::Range, 5, 95, 45, "%"}};
void prepareLighthouse(const FrameInfo& f, Scene& s) {
  s.a = fromHex(f.param[1]);
  s.b = fromHex(f.param[2]);
  s.k[0] = float(f.param[3]);
  s.k[1] = 1.0f / percent(f.param[4]);
  s.k[2] = f.t * (1.0f / 4.0f);
}
Color lighthouse(const Scene& s, const LedPos& p) {
  const float lag = wrap01(s.k[2] - s.k[0] * p.turn);  // how long ago the beam passed, in beams
  const float tail = clamp01(1.0f - lag * s.k[1]);
  const float front = clamp01(1.0f - (1.0f - lag) * 20.0f);  // comes on softly
  const float light = tail * tail;
  return mix(s.b, s.a, light > front ? light : front);
}

// ---------------------------------------------------------------- moving

constexpr ParamInfo kColorWaves[] = {
    kSpeedBothWays,
    {"palette", "Palette", ParamKind::Palette, 0, kPaletteCount - 1, int32_t(PaletteId::Party), ""},
    {"waves", "Waves", ParamKind::Range, 5, 80, 15, "/10"},
    {"spread", "Colour spread", ParamKind::Range, 0, 300, 60, "%"},
    {"twist", "Turns round the tree", ParamKind::Range, 0, 3, 0, ""}};
void prepareColorWaves(const FrameInfo& f, Scene& s) {
  s.palette = PaletteId(f.param[1]);
  s.k[0] = float(f.param[2]) * 0.1f;
  s.k[1] = percent(f.param[3]);
  s.k[2] = float(f.param[4]);
  s.k[3] = f.t * (1.0f / 32.0f);
  s.k[4] = f.t * (1.0f / 16.0f);
}
Color colorWaves(const Scene& s, const LedPos& p) {
  const float across = p.x * s.perRadius, twist = s.k[2] * p.turn;
  const Color color = paletteCycle(s.palette, p.height * s.k[1] + across * 0.08f - s.k[3] + twist);
  const float wave = 0.5f + 0.5f * std::sin(kTau * (p.height * s.k[0] - s.k[4] + twist) + across * 0.6f);
  return scale(color, 0.4f + 0.6f * wave * wave);
}

constexpr ParamInfo kColorWipe[] = {
    kSpeed,
    {"palette", "Palette", ParamKind::Palette, 0, kPaletteCount - 1, int32_t(PaletteId::Rainbow), ""},
    {"dir", "Direction", ParamKind::Choice, 0, 3, 0, "up|down|left to right|around"},
    {"soft", "Softness", ParamKind::Range, 1, 100, 8, "%"}};
constexpr uint32_t kWipes = 1024;  // in 4096 s
void prepareWipeColors(Scene& s, uint32_t number) {
  s.a = paletteCycle(s.palette, float(number) * kGolden);
  s.b = paletteCycle(s.palette, float((number + kWipes - 1) % kWipes) * kGolden);
}
void prepareColorWipe(const FrameInfo& f, Scene& s) {
  s.palette = PaletteId(f.param[1]);
  s.choice = uint8_t(f.param[2]);
  const float soft = percent(f.param[3]);
  const Cycle wipe = cycleAt(f.t * (1.0f / 4.0f), kWipes);
  prepareWipeColors(s, wipe.number);
  s.k[0] = 1.0f / soft;
  s.k[1] = -0.5f * soft + wipe.passed * (1.0f + soft);  // where the front is
}
Color colorWipe(const Scene& s, const LedPos& p) {
  float q = p.height;
  if (s.choice == 1) q = 1.0f - p.height;
  if (s.choice == 2) q = 0.5f + 0.5f * p.x * s.perRadius;
  if (s.choice == 3) q = wrap01(p.turn + 0.5f);  // starts at the back, where nobody looks
  return mix(s.b, s.a, smoothstep((s.k[1] - q) * s.k[0] + 0.5f));
}

constexpr ParamInfo kRisingRings[] = {
    kSpeedBothWays,
    {"palette", "Palette", ParamKind::Palette, 0, kPaletteCount - 1, int32_t(PaletteId::Christmas), ""},
    {"count", "Rings", ParamKind::Range, 1, 12, 4, ""},
    {"width", "Width", ParamKind::Range, 10, 100, 60, "%"},
    {"soft", "Softness", ParamKind::Range, 2, 100, 30, "%"}};
void prepareRisingRings(const FrameInfo& f, Scene& s) {
  s.palette = PaletteId(f.param[1]);
  s.k[0] = float(f.param[2]);
  s.k[1] = 0.5f * percent(f.param[3]);
  s.k[2] = 1.0f / percent(f.param[4]);
  s.k[3] = f.t * (1.0f / 2.0f);
  s.choice = f.param[3] >= 100 ? 1 : 0;  // no gaps between the rings
}
Color risingRings(const Scene& s, const LedPos& p) {
  const float q = s.k[0] * p.height - s.k[3];
  const uint32_t ring = uint32_t(floorInt(q)) & 2047u;  // 2048 rings in 4096 s
  const Color color = paletteCycle(s.palette, float(ring) * kGolden);
  return s.choice != 0 ? color : scale(color, stripe(q, s.k[1], s.k[2]));
}

constexpr ParamInfo kRipples[] = {
    kSpeed,
    {"palette", "Palette", ParamKind::Palette, 0, kPaletteCount - 1, int32_t(PaletteId::Rainbow), ""},
    {"size", "Size", ParamKind::Range, 20, 120, 85, "%"},
    {"width", "Width", ParamKind::Range, 2, 30, 9, "%"}};
void prepareRipples(const FrameInfo& f, Scene& s) {
  s.palette = PaletteId(f.param[1]);
  const float wanted = percent(f.param[3]), finest = 1.3f * f.map->shape().spacing;
  const float width = wanted > finest ? wanted : finest;
  s.balls = 3;
  for (uint8_t i = 0; i < s.balls; ++i) {
    const Cycle ripple = cycleAt(f.t * (1.0f / 4.0f) + float(i) * (1.0f / 3.0f), 1024);
    const uint32_t dice = hash32(f.seed ^ ((ripple.number * 3 + i) * kMixer));
    const LedPos& centre = pickLed(*f.map, dice, 0.0f);  // on an LED, so its first flash is seen
    const float left = 1.0f - ripple.passed, begun = clamp01(ripple.passed * 12.0f);
    s.ball[i] = {centre.x, centre.y, centre.z, ripple.passed * percent(f.param[2]),
                 scale(paletteCycle(s.palette, chance(dice)), left * left * begun)};
    s.k[i] = 1.0f / ((2.0f * s.ball[i].size + width) * width);
  }
}
Color ripples(const Scene& s, const LedPos& p) {
  Color color{};
  for (uint8_t i = 0; i < s.balls; ++i) {
    const Scene::Ball& b = s.ball[i];
    const float light = 1.0f - std::fabs(distance2(p, b) - b.size * b.size) * s.k[i];
    if (light > 0.0f) color = add(color, scale(b.color, light));
  }
  return color;
}

constexpr ParamInfo kSweepingPlane[] = {
    kSpeed,
    {"palette", "Palette", ParamKind::Palette, 0, kPaletteCount - 1, int32_t(PaletteId::Rainbow), ""},
    {"soft", "Softness", ParamKind::Range, 1, 60, 8, "%"}};
void prepareSweepingPlane(const FrameInfo& f, Scene& s) {
  s.palette = PaletteId(f.param[1]);
  const float soft = percent(f.param[2]);
  const Cycle sweep = cycleAt(f.t * (1.0f / 4.0f), kWipes);
  prepareWipeColors(s, sweep.number);
  const uint32_t dice = hash32(f.seed ^ (sweep.number * kMixer));
  const float around = kTau * chance(dice), up = kPi * 0.8f * (chance(dice + 1) - 0.5f);
  s.k[0] = std::cos(up) * std::sin(around);
  s.k[1] = std::sin(up);
  s.k[2] = std::cos(up) * std::cos(around);
  float lowest = 1e9f, highest = -1e9f;
  for (const LedPos& p : *f.map) {
    if ((p.flags & kUnknown) != 0) continue;
    const float at = p.x * s.k[0] + p.y * s.k[1] + p.z * s.k[2];
    if (at < lowest) lowest = at;
    if (at > highest) highest = at;
  }
  s.k[3] = lowest - 0.5f * soft + sweep.passed * (highest - lowest + soft);
  s.k[4] = 1.0f / soft;
}
Color sweepingPlane(const Scene& s, const LedPos& p) {
  const float at = p.x * s.k[0] + p.y * s.k[1] + p.z * s.k[2];
  return mix(s.b, s.a, smoothstep((s.k[3] - at) * s.k[4] + 0.5f));
}

// ---------------------------------------------------------------- nature

constexpr ParamInfo kSnowfall[] = {kSpeed,
                                   {"color", "Flakes", ParamKind::Color, 0, 0xFFFFFF, 0xFFEBD2, ""},
                                   {"ground", "Ground", ParamKind::Color, 0, 0xFFFFFF, 0x040A2E, ""},
                                   {"flakes", "Number of flakes", ParamKind::Range, 4, Scene::kMaxBalls, 24, ""},
                                   {"size", "Size", ParamKind::Range, 3, 20, 8, "%"}};
void prepareSnowfall(const FrameInfo& f, Scene& s) {
  s.a = fromHex(f.param[1]);
  s.b = fromHex(f.param[2]);
  s.balls = uint8_t(f.param[3]);
  for (uint32_t i = 0; i < s.balls; ++i) {
    // Every flake sinks again and again, each time somewhere else.
    const uint32_t flake = hash32(i ^ f.seed);
    const uint32_t falls = 500u + (flake & 255u);  // one fall takes 5.4 to 8.2 s
    const Cycle fall = cycleAt(f.t * float(falls) * (1.0f / 4096.0f) + chance(flake), falls);
    const uint32_t dice = hash32(flake ^ (fall.number * kMixer));
    const float y = 1.15f - 1.3f * fall.passed;  // starts above the tree, ends below it
    const float angle = kTau * chance(dice) + 0.4f * std::sin(kTau * fall.passed);
    const float r = f.map->shape().radiusAt(y);
    s.ball[i] = {r * std::sin(angle), y, r * std::cos(angle), 0.0f, {}};
  }
  const float wanted = percent(f.param[4]), finest = 1.2f * f.map->shape().spacing;
  const float size = wanted > finest ? wanted : finest;
  s.k[0] = 1.0f / (size * size);
}
Color snowfall(const Scene& s, const LedPos& p) {
  float light = 0.0f;
  for (uint8_t i = 0; i < s.balls; ++i) {
    const float dy = p.y - s.ball[i].y, near = 1.0f - dy * dy * s.k[0];
    if (near <= 0.0f) continue;  // most flakes are far above or below
    const float dx = p.x - s.ball[i].x, dz = p.z - s.ball[i].z, k = near - (dx * dx + dz * dz) * s.k[0];
    if (k > 0.0f) light += k * k;
  }
  return mix(s.b, s.a, clamp01(light));
}

constexpr ParamInfo kMeteorShower[] = {
    kSpeed,
    {"palette", "Palette", ParamKind::Palette, 0, kPaletteCount - 1, int32_t(PaletteId::Frost), ""},
    {"columns", "Columns", ParamKind::Range, 4, 24, 12, ""},
    {"tail", "Tail", ParamKind::Range, 10, 80, 40, "%"}};
void prepareMeteorShower(const FrameInfo& f, Scene& s) {
  s.palette = PaletteId(f.param[1]);
  s.k[0] = float(f.param[2]);
  s.k[1] = percent(f.param[3]);
  s.k[2] = 1.0f / s.k[1];
}
Color meteorShower(const FrameInfo& f, const Scene& s, const LedPos& p) {
  const float q = p.turn * s.k[0];
  const uint32_t column = hash32((uint32_t(floorInt(q)) + 1u) ^ f.seed);
  const uint32_t falls = 1000u + (column & 511u);  // one takes 2.7 to 4.1 s
  const Cycle fall = cycleAt(f.t * float(falls) * (1.0f / 4096.0f) + chance(column), falls);
  const float above = p.height - (1.1f - 1.7f * fall.passed);  // the head falls, the tail is above it
  float light = 0.0f;
  if (above >= 0.0f && above < s.k[1]) {
    light = 1.0f - above * s.k[2];
    light *= light;
  } else if (above < 0.0f && above > -0.05f) {
    light = 1.0f + above * 20.0f;
  }
  if (light <= 0.0f) return Color{};
  const float edge = 1.0f - std::fabs(2.0f * wrap01(q) - 1.0f);  // brightest in the middle of its column
  const uint32_t dice = hash32(column ^ (fall.number * kMixer));
  return scale(paletteCycle(s.palette, 0.2f + 0.3f * chance(dice)), light * smoothstep(edge * 1.6f));
}

constexpr ParamInfo kFire[] = {
    kSpeed,
    {"palette", "Palette", ParamKind::Palette, 0, kPaletteCount - 1, int32_t(PaletteId::Fire), ""},
    {"height", "Height of the flames", ParamKind::Range, 30, 150, 90, "%"},
    {"detail", "Detail", ParamKind::Range, 2, 10, 5, ""}};
void prepareFire(const FrameInfo& f, Scene& s) {
  s.palette = PaletteId(f.param[1]);
  s.k[0] = 1.25f / percent(f.param[2]);
  s.k[1] = float(f.param[3]);
  s.k[2] = f.t * 1.5f;
  s.k[3] = f.t * 3.0f;
  s.k[4] = f.t * 0.25f;
}
Color fire(const FrameInfo& f, const Scene& s, const LedPos& p) {
  const float x = p.x * s.k[1], y = p.y * s.k[1] * 0.6f, z = p.z * s.k[1];
  const float broad = noise3(x, y - s.k[2], z + s.k[4], f.seed);
  const float fine = noise3(x * 2.1f, y * 2.1f - s.k[3], z * 2.1f, f.seed + 1);
  const float heat = 1.0f + 1.2f * (broad - 0.5f) + 0.7f * (fine - 0.5f) - p.height * s.k[0];
  return paletteAt(s.palette, clamp01(heat));
}

constexpr ParamInfo kAurora[] = {
    kSpeed,
    {"palette", "Palette", ParamKind::Palette, 0, kPaletteCount - 1, int32_t(PaletteId::Northern), ""},
    {"curtains", "Curtains", ParamKind::Range, 1, 8, 4, ""}};
void prepareAurora(const FrameInfo& f, Scene& s) {
  s.palette = PaletteId(f.param[1]);
  s.k[0] = float(f.param[2]) * 0.9f;
  s.k[1] = f.t * 0.125f;
  s.k[2] = f.t * 0.0625f;
}
Color aurora(const FrameInfo& f, const Scene& s, const LedPos& p) {
  const float x = p.x * s.k[0], z = p.z * s.k[0];
  const float a = noise3(x + s.k[1], p.y * 0.9f + s.k[2], z, f.seed);
  const float b = noise3(p.x * 1.5f, p.y * 1.3f - s.k[1], p.z * 1.5f + s.k[2], f.seed + 1);
  // Bright where the noise crosses its middle value: thin curtains, stretched upwards.
  const float curtain = smoothstep(1.0f - 6.0f * std::fabs(a - 0.5f));
  const float foot = clamp01(0.25f + p.height * 5.0f), fade = 1.0f - 0.45f * p.height;
  return scale(paletteAt(s.palette, clamp01(0.15f + 0.65f * p.height + 0.9f * (b - 0.5f))),
               0.07f + 0.93f * curtain * foot * fade);
}

constexpr ParamInfo kLava[] = {
    kSpeed,
    {"palette", "Palette", ParamKind::Palette, 0, kPaletteCount - 1, int32_t(PaletteId::Sunset), ""},
    {"size", "Size of the patches", ParamKind::Range, 10, 60, 25, "%"}};
void prepareLava(const FrameInfo& f, Scene& s) {
  s.palette = PaletteId(f.param[1]);
  s.k[0] = 100.0f / float(f.param[2]);
  s.k[1] = f.t * 0.125f;
}
Color lava(const FrameInfo& f, const Scene& s, const LedPos& p) {
  const float x = p.x * s.k[0], y = p.y * s.k[0], z = p.z * s.k[0];
  const float broad = noise3(x + s.k[1], y - s.k[1], z, f.seed);
  const float fine = noise3(x * 1.9f - s.k[1], y * 1.7f + 37.0f, z * 1.9f, f.seed + 1);
  // Noise stays close to its middle value most of the time; stretched, it uses the whole palette.
  return paletteAt(s.palette, clamp01((0.65f * broad + 0.35f * fine - 0.5f) * 2.4f + 0.5f));
}

// ---------------------------------------------------------------- sparkle

constexpr ParamInfo kTwinkle[] = {
    kSpeed,
    {"palette", "Palette", ParamKind::Palette, 0, kPaletteCount - 1, int32_t(PaletteId::Christmas), ""},
    {"ground", "Ground", ParamKind::Color, 0, 0xFFFFFF, 0x062008, ""},
    {"density", "Density", ParamKind::Range, 5, 100, 35, "%"}};
void prepareTwinkle(const FrameInfo& f, Scene& s) {
  s.palette = PaletteId(f.param[1]);
  s.a = fromHex(f.param[2]);
  s.k[0] = percent(f.param[3]);
  s.k[1] = f.t * (640.0f / 4096.0f);  // one glow takes 6.4 s
}
Color twinkle(const FrameInfo& f, const Scene& s, const LedPos& p) {
  const uint32_t bulb = hash32((uint32_t(p.index) * 4099u) ^ f.seed);  // every bulb has a rhythm of its own
  const Cycle glow = cycleAt(s.k[1] + chance(bulb), 640);
  const uint32_t dice = hash32(bulb ^ (glow.number * kMixer));
  if (float(dice >> 8) * (1.0f / 16777216.0f) >= s.k[0]) return s.a;
  const float rise = std::sin(kPi * glow.passed);
  return mix(s.a, paletteCycle(s.palette, chance(dice)), rise * rise);
}

constexpr ParamInfo kGlitter[] = {
    kSpeed,
    {"palette", "Palette", ParamKind::Palette, 0, kPaletteCount - 1, int32_t(PaletteId::Sunset), ""},
    {"color", "Sparks", ParamKind::Color, 0, 0xFFFFFF, 0xFFDCB4, ""},
    {"rate", "Density", ParamKind::Range, 1, 50, 10, "%"},
    {"ground", "Background", ParamKind::Range, 0, 100, 25, "%"}};
void prepareGlitter(const FrameInfo& f, Scene& s) {
  s.palette = PaletteId(f.param[1]);
  s.a = fromHex(f.param[2]);
  s.k[0] = percent(f.param[3]);
  s.k[1] = percent(f.param[4]);
  s.k[2] = f.t * 2.0f;  // one spark takes half a second
  s.k[3] = f.t * (1.0f / 32.0f);
}
Color glitter(const FrameInfo& f, const Scene& s, const LedPos& p) {
  const Color ground = scale(paletteCycle(s.palette, p.height * 0.5f - s.k[3]), s.k[1]);
  const uint32_t bulb = hash32((uint32_t(p.index) * 4099u) ^ f.seed);
  const Cycle spark = cycleAt(s.k[2] + chance(bulb), 8192);
  if (chance(bulb ^ (spark.number * kMixer)) >= s.k[0]) return ground;
  const float left = 1.0f - spark.passed;
  return mix(ground, s.a, left * left);
}

constexpr ParamInfo kFireworks[] = {
    kSpeed,
    {"palette", "Palette", ParamKind::Palette, 0, kPaletteCount - 1, int32_t(PaletteId::Rainbow), ""},
    {"size", "Size", ParamKind::Range, 15, 80, 45, "%"}};
constexpr float kLaunch = 0.3f;  // share of its time a rocket needs to rise
void prepareFireworks(const FrameInfo& f, Scene& s) {
  s.palette = PaletteId(f.param[1]);
  const TreeShape& shape = f.map->shape();
  const float width = 1.4f * shape.spacing > 0.09f ? 1.4f * shape.spacing : 0.09f;
  s.balls = 2;
  for (uint8_t i = 0; i < s.balls; ++i) {
    const Cycle shot = cycleAt(f.t * (1.0f / 4.0f) + float(i) * 0.5f, 1024);
    const uint32_t dice = hash32(f.seed ^ ((shot.number * 2 + i) * kMixer));
    const LedPos& target = pickLed(*f.map, dice, 0.5f);
    Scene::Ball& b = s.ball[i];
    if (shot.passed < kLaunch) {  // a small ball of light climbs along the outside of the tree
      const float rise = shot.passed * (1.0f / kLaunch), y = target.y * rise * (2.0f - rise);
      const float out = shape.radiusAt(y), angle = kTau * target.turn;
      b = {out * std::sin(angle), y, out * std::cos(angle), 0.0f, scale({200.0f, 120.0f, 50.0f}, clamp01(rise * 8.0f))};
    } else {  // ... and becomes a sphere that grows, sinks a little and fades
      const float passed = (shot.passed - kLaunch) * (1.0f / (1.0f - kLaunch)), left = 1.0f - passed;
      b = {target.x, target.y - 0.12f * passed * passed, target.z, percent(f.param[2]) * (1.0f - left * left * left),
           scale(mix({255.0f, 235.0f, 200.0f}, paletteCycle(s.palette, chance(dice)), clamp01(passed * 6.0f)),
                 left * left)};
    }
    s.k[i] = 1.0f / ((2.0f * b.size + width) * width);
  }
}
Color fireworks(const Scene& s, const LedPos& p) {
  Color color{};
  for (uint8_t i = 0; i < s.balls; ++i) {
    const Scene::Ball& b = s.ball[i];
    float d = distance2(p, b) - b.size * b.size;
    if (d < 0.0f) d *= 0.6f;  // the inside of the sphere keeps some light
    const float light = 1.0f - std::fabs(d) * s.k[i];
    if (light > 0.0f) color = add(color, scale(b.color, light));
  }
  return color;
}

// ---------------------------------------------------------------- pictures

// 16 x 16 points, one number per row from the top, highest bit on the left. Drawn boldly: on a
// tree with 300 LEDs a line of one point falls between them.
constexpr uint8_t kPicturePoints = 16;
constexpr uint16_t kPictures[][kPicturePoints] = {
    // heart
    {0x0000, 0x3C3C, 0x7E7E, 0x7E7E, 0xFFFF, 0xFFFF, 0xFFFF, 0x7FFE, 0x3FFC, 0x1FF8, 0x0FF0, 0x07E0, 0x03C0, 0x0180,
     0x0000, 0x0000},
    // star
    {0x0180, 0x0180, 0x03C0, 0x03C0, 0x07E0, 0xFFFF, 0xFFFF, 0x7FFE, 0x1FF8, 0x1FF8, 0x3FFC, 0x3FFC, 0x7E7E, 0x781E,
     0xE007, 0x0000},
    // snowflake
    {0x0180, 0x0180, 0x0180, 0x6186, 0x718E, 0x7DBE, 0x1FF8, 0x07E0, 0x07E0, 0x1FF8, 0x7DBE, 0x718E, 0x6186, 0x0180,
     0x0180, 0x0180},
    // tree
    {0x0180, 0x03C0, 0x07E0, 0x0FF0, 0x07E0, 0x0FF0, 0x1FF8, 0x3FFC, 0x0FF0, 0x1FF8, 0x3FFC, 0x7FFE, 0xFFFF, 0x0180,
     0x0180, 0x0000},
    // smiley
    {0x0FF0, 0x3FFC, 0x7FFE, 0x7FFE, 0xF3CF, 0xE187, 0xE187, 0xF3CF, 0xFFFF, 0xFFFF, 0xE007, 0xE007, 0x700E, 0x7C3E,
     0x3FFC, 0x0FF0},
    // bell
    {0x0180, 0x07E0, 0x0FF0, 0x0FF0, 0x1FF8, 0x1FF8, 0x1FF8, 0x1FF8, 0x3FFC, 0x3FFC, 0x7FFE, 0xFFFF, 0xFFFF, 0x03C0,
     0x03C0, 0x0000}};
constexpr uint8_t kPictureCount = sizeof(kPictures) / sizeof(kPictures[0]);

// From where a picture can be seen. Small copies side by side would melt into a band, so for "all
// sides" it stays large and turns slowly: everybody has it straight ahead twice in a turn.
enum Sides : uint8_t { kFrontAndBack, kFrontOnly, kAround, kAllSides };
constexpr const char kSidesWords[] = "front and back|front only|around|all sides";
constexpr float kPerTurnS = 1.0f / 16.0f;

void lay(int32_t sides, float turned, Scene& s) {
  s.sides = uint8_t(sides);
  s.turned = turned;
  s.turnedCos = std::cos(kTau * turned);
  s.turnedSin = std::sin(kTau * turned);
}

// Where an LED lies on a flat picture: `u` to the right and `v` up, in heights of the tree.
// Behind the tree left and right change places, so that a picture can be read from there too.
struct Place {
  float u, v;
  bool shown;
};
Place onPicture(const LedPos& p, const Scene& s, const TreeShape& shape) {
  if ((p.flags & kUnknown) != 0 && shape.dims > 1) return {0.0f, 0.0f, false};  // sharp pictures: no guessed places
  if (s.sides == kAround) {  // laid round the tree at half its height, the edges meet at the back
    return {(wrap01(p.turn - s.turned + 0.5f) - 0.5f) * kTau * shape.radiusAt(0.5f), p.y, true};
  }
  const float x = p.x * s.turnedCos - p.z * s.turnedSin, z = p.x * s.turnedSin + p.z * s.turnedCos;
  const bool back = (shape.dims > 2 || s.sides == kAllSides) && z < 0.0f;
  return {back ? -x : x, p.y, !(back && s.sides == kFrontOnly)};
}

// Blended from the four nearest points of a picture.
template <typename Point>
auto sample(float column, float row, const Point& point) -> decltype(point(0, 0)) {
  const float c = column - 0.5f, r = row - 0.5f;
  const int32_t c0 = floorInt(c), r0 = floorInt(r);
  const float tc = c - float(c0);
  return mix(mix(point(c0, r0), point(c0 + 1, r0), tc), mix(point(c0, r0 + 1), point(c0 + 1, r0 + 1), tc), r - float(r0));
}

constexpr ParamInfo kPicture[] = {
    kSpeed,
    {"picture", "Picture", ParamKind::Choice, 0, kPictureCount - 1, 0, "heart|star|snowflake|tree|smiley|bell"},
    {"color", "Colour", ParamKind::Color, 0, 0xFFFFFF, 0xFF0A14, ""},
    {"ground", "Ground", ParamKind::Color, 0, 0xFFFFFF, 0x080204, ""},
    {"size", "Size", ParamKind::Range, 20, 100, 46, "%"},
    {"height", "Height", ParamKind::Range, 0, 100, 27, "%"},
    {"pulse", "Pulse", ParamKind::Range, 0, 50, 15, "%"},
    {"sides", "Seen from", ParamKind::Choice, 0, kAllSides, kFrontAndBack, kSidesWords}};
void preparePicture(const FrameInfo& f, Scene& s) {
  s.choice = uint8_t(f.param[1]);
  s.a = fromHex(f.param[2]);
  s.b = fromHex(f.param[3]);
  const float beat = 1.0f - percent(f.param[6]) * (0.5f - 0.5f * std::cos(kTau * f.t * 0.5f));
  s.k[0] = float(kPicturePoints) / (percent(f.param[4]) * beat);  // points per height of the tree
  s.k[1] = percent(f.param[5]);
  lay(f.param[7], f.param[7] == kAllSides ? wrap01(f.t * kPerTurnS) : 0.0f, s);
}
Color picture(const FrameInfo& f, const Scene& s, const LedPos& p) {
  const Place at = onPicture(p, s, f.map->shape());
  if (!at.shown) return Color{};
  const uint16_t* rows = kPictures[s.choice];
  const auto point = [rows](int32_t column, int32_t row) {
    if (column < 0 || column >= kPicturePoints || row < 0 || row >= kPicturePoints) return 0.0f;
    return float((rows[row] >> (kPicturePoints - 1 - column)) & 1);
  };
  constexpr float kMiddle = 0.5f * kPicturePoints;
  return mix(s.b, s.a, sample(kMiddle + at.u * s.k[0], kMiddle + (s.k[1] - at.v) * s.k[0], point));
}

constexpr ParamInfo kText[] = {kSpeed,
                               {"color", "Colour", ParamKind::Color, 0, 0xFFFFFF, 0xFFB43C, ""},
                               {"ground", "Ground", ParamKind::Color, 0, 0xFFFFFF, 0x080008, ""},
                               {"size", "Size", ParamKind::Range, 20, 90, 40, "%"},
                               {"height", "Height", ParamKind::Range, 0, 100, 26, "%"},
                               {"sides", "Seen from", ParamKind::Choice, 0, kAllSides, kFrontAndBack, kSidesWords}};
void prepareText(const FrameInfo& f, Scene& s) {
  s.a = fromHex(f.param[1]);
  s.b = fromHex(f.param[2]);
  s.k[0] = float(kGlyphRows) / percent(f.param[3]);  // points per height of the tree
  s.k[1] = percent(f.param[4]);
  s.columns = uint16_t(textColumns(f.text, s.column, kMaxTextColumns));
  // The text comes in from the right and is gone on the left before it starts again.
  const float room = 2.0f * kPi * f.map->shape().baseRadius * s.k[0];
  s.k[2] = float(s.columns) + room;
  const int32_t run = floorInt(f.t * 6.0f / s.k[2]);
  s.k[3] = f.t * 6.0f - s.k[2] * float(run) - 0.5f * room;
  // Round the tree the letters enter and leave at one place, where nobody can read them. For "all
  // sides" that place moves on by a quarter of a turn from one run to the next.
  const bool all = f.param[5] == kAllSides;
  lay(all ? int32_t(kAround) : f.param[5], all ? 0.25f * float(run & 3) : 0.0f, s);
}
Color text(const FrameInfo& f, const Scene& s, const LedPos& p) {
  const Place at = onPicture(p, s, f.map->shape());
  if (!at.shown) return Color{};
  const auto point = [&s](int32_t column, int32_t row) {
    if (column < 0 || column >= int32_t(s.columns) || row < 0 || row >= kGlyphRows) return 0.0f;
    return float((s.column[column] >> row) & 1);
  };
  const float column = at.u * s.k[0] + s.k[3], row = 0.5f * kGlyphRows + (s.k[1] - at.v) * s.k[0];
  return mix(s.b, s.a, sample(column, row, point));
}

constexpr ParamInfo kFilm[] = {kSpeed,
                               {"film", "Picture", ParamKind::Range, 0, kFilmSlots - 1, 0, ""},
                               {"ground", "Ground", ParamKind::Color, 0, 0xFFFFFF, 0x080204, ""},
                               {"size", "Size", ParamKind::Range, 20, 100, 46, "%"},
                               {"height", "Height", ParamKind::Range, 0, 100, 27, "%"},
                               {"soft", "Softness", ParamKind::Range, 0, 100, 50, "%"},
                               {"sides", "Seen from", ParamKind::Choice, 0, kAllSides, kFrontAndBack, kSidesWords}};
void prepareFilm(const FrameInfo& f, Scene& s) {
  s.b = fromHex(f.param[2]);
  if (f.film != nullptr) {
    const uint8_t longer = f.film->width() > f.film->height() ? f.film->width() : f.film->height();
    s.k[0] = float(longer) / percent(f.param[3]);  // points per height of the tree
    s.moment = f.film->at(f.t, percent(f.param[5]));
  }
  s.k[1] = percent(f.param[4]);
  lay(f.param[6], f.param[6] == kAllSides ? wrap01(f.t * kPerTurnS) : 0.0f, s);
}
Color film(const FrameInfo& f, const Scene& s, const LedPos& p) {
  const Place at = onPicture(p, s, f.map->shape());
  if (!at.shown) return Color{};
  if (f.film == nullptr) return s.b;
  const Film& own = *f.film;
  const float column = 0.5f * float(own.width()) + at.u * s.k[0], row = 0.5f * float(own.height()) + (s.k[1] - at.v) * s.k[0];
  const auto shown = [&](uint16_t frame) {
    return sample(column, row, [&](int32_t c, int32_t r) { return own.point(frame, c, r, s.b); });
  };
  const Color now = shown(s.moment.now);
  return s.moment.share > 0.0f ? mix(now, shown(s.moment.next), s.moment.share) : now;
}

// ---------------------------------------------------------------- the list

template <size_t N>
constexpr EffectInfo effect(const char* key, const char* name, const char* group, uint8_t dims,
                            const ParamInfo (&params)[N]) {
  static_assert(N <= kMaxParams, "too many parameters");
  return {key, name, group, dims, params, uint8_t(N)};
}

constexpr EffectInfo kInfo[] = {
    effect("solid", "One colour", "Colours", 1, kSolid),
    effect("gradient", "Gradient", "Colours", 1, kGradient),
    effect("flag", "Flag", "Colours", 1, kFlag),
    effect("candycane", "Candy cane", "Turning", 2, kCandyCane),
    effect("spiral", "Rainbow spiral", "Turning", 2, kRainbowSpiral),
    effect("helix", "Double helix", "Turning", 2, kDoubleHelix),
    effect("lighthouse", "Lighthouse", "Turning", 3, kLighthouse),
    effect("waves", "Colour waves", "Moving", 1, kColorWaves),
    effect("wipe", "Colour wipe", "Moving", 1, kColorWipe),
    effect("rings", "Rising rings", "Moving", 1, kRisingRings),
    effect("ripples", "Ripples", "Moving", 2, kRipples),
    effect("plane", "Sweeping plane", "Moving", 2, kSweepingPlane),
    effect("snowfall", "Snowfall", "Nature", 2, kSnowfall),
    effect("meteors", "Meteor shower", "Nature", 2, kMeteorShower),
    effect("fire", "Fire", "Nature", 1, kFire),
    effect("aurora", "Aurora", "Nature", 2, kAurora),
    effect("lava", "Lava", "Nature", 2, kLava),
    effect("twinkle", "Twinkle", "Sparkle", 1, kTwinkle),
    effect("glitter", "Glitter", "Sparkle", 1, kGlitter),
    effect("fireworks", "Fireworks", "Sparkle", 2, kFireworks),
    effect("picture", "Picture", "Pictures", 2, kPicture),
    effect("text", "Text", "Pictures", 2, kText),
    effect("film", "Own pictures", "Pictures", 2, kFilm),
};
static_assert(sizeof(kInfo) / sizeof(kInfo[0]) == kEffectCount, "one line per effect");

}  // namespace

const EffectInfo& effectInfo(EffectId id) { return kInfo[uint8_t(id) < kEffectCount ? uint8_t(id) : 0]; }

EffectId effectByKey(const char* key) {
  for (uint8_t i = 0; i < kEffectCount; ++i) {
    if (std::strcmp(kInfo[i].key, key) == 0) return EffectId(i);
  }
  return EffectId::Count;
}

int32_t limitParam(const ParamInfo& info, int32_t value) {
  return value < info.lowest ? info.lowest : (value > info.highest ? info.highest : value);
}

ParamValues initialParams(EffectId id) {
  const EffectInfo& info = effectInfo(id);
  ParamValues values;
  for (uint8_t i = 0; i < info.paramCount; ++i) values.value[i] = info.params[i].initial;
  return values;
}

float clockRate(EffectId id, const ParamValues& params) {
  const EffectInfo& info = effectInfo(id);
  for (uint8_t i = 0; i < info.paramCount; ++i) {
    if (std::strcmp(info.params[i].key, "speed") == 0) return percent(params.value[i]);
  }
  return 1.0f;
}

void prepareScene(EffectId id, const FrameInfo& f, Scene& s) {
  s.perRadius = 1.0f / f.map->shape().baseRadius;
  switch (id) {
    case EffectId::Solid:         prepareSolid(f, s); break;
    case EffectId::Gradient:      prepareGradient(f, s); break;
    case EffectId::Flag:          prepareFlag(f, s); break;
    case EffectId::CandyCane:     prepareCandyCane(f, s); break;
    case EffectId::RainbowSpiral: prepareRainbowSpiral(f, s); break;
    case EffectId::DoubleHelix:   prepareDoubleHelix(f, s); break;
    case EffectId::Lighthouse:    prepareLighthouse(f, s); break;
    case EffectId::ColorWaves:    prepareColorWaves(f, s); break;
    case EffectId::ColorWipe:     prepareColorWipe(f, s); break;
    case EffectId::RisingRings:   prepareRisingRings(f, s); break;
    case EffectId::Ripples:       prepareRipples(f, s); break;
    case EffectId::SweepingPlane: prepareSweepingPlane(f, s); break;
    case EffectId::Snowfall:      prepareSnowfall(f, s); break;
    case EffectId::MeteorShower:  prepareMeteorShower(f, s); break;
    case EffectId::Fire:          prepareFire(f, s); break;
    case EffectId::Aurora:        prepareAurora(f, s); break;
    case EffectId::Lava:          prepareLava(f, s); break;
    case EffectId::Twinkle:       prepareTwinkle(f, s); break;
    case EffectId::Glitter:       prepareGlitter(f, s); break;
    case EffectId::Fireworks:     prepareFireworks(f, s); break;
    case EffectId::Picture:       preparePicture(f, s); break;
    case EffectId::Text:          prepareText(f, s); break;
    case EffectId::Film:          prepareFilm(f, s); break;
    case EffectId::Count:         break;
  }
}

Color effectColor(EffectId id, const FrameInfo& f, const Scene& s, const LedPos& p) {
  switch (id) {
    case EffectId::Solid:         return s.a;
    case EffectId::Gradient:      return gradient(s, p);
    case EffectId::Flag:          return flag(s, p);
    case EffectId::CandyCane:     return candyCane(s, p);
    case EffectId::RainbowSpiral: return rainbowSpiral(s, p);
    case EffectId::DoubleHelix:   return doubleHelix(s, p);
    case EffectId::Lighthouse:    return lighthouse(s, p);
    case EffectId::ColorWaves:    return colorWaves(s, p);
    case EffectId::ColorWipe:     return colorWipe(s, p);
    case EffectId::RisingRings:   return risingRings(s, p);
    case EffectId::Ripples:       return ripples(s, p);
    case EffectId::SweepingPlane: return sweepingPlane(s, p);
    case EffectId::Snowfall:      return snowfall(s, p);
    case EffectId::MeteorShower:  return meteorShower(f, s, p);
    case EffectId::Fire:          return fire(f, s, p);
    case EffectId::Aurora:        return aurora(f, s, p);
    case EffectId::Lava:          return lava(f, s, p);
    case EffectId::Twinkle:       return twinkle(f, s, p);
    case EffectId::Glitter:       return glitter(f, s, p);
    case EffectId::Fireworks:     return fireworks(s, p);
    case EffectId::Picture:       return picture(f, s, p);
    case EffectId::Text:          return text(f, s, p);
    case EffectId::Film:          return film(f, s, p);
    case EffectId::Count:         break;
  }
  return Color{};
}

Color testBand(float t, const TreeShape& shape, const LedPos& p) {
  constexpr float kRiseS = 5.0f;
  constexpr Color kBand{255.0f, 190.0f, 130.0f}, kGround{0.0f, 0.0f, 14.0f};
  if ((p.flags & kUnknown) != 0) return Color{};
  t -= kBandS * float(floorInt(t / kBandS));
  float light;
  if (t < kRiseS) {
    const float half = shape.spacing > 0.04f ? 1.5f * shape.spacing : 0.06f;
    const float at = -half + (1.0f + 2.0f * half) * t / kRiseS;
    light = 1.0f - std::fabs(p.height - at) / half;
  } else {
    // Starts and ends at the back; the front is reached half-way.
    const float away = std::fabs(p.turn - wrap01((t - kRiseS) / (kBandS - kRiseS) + 0.5f));
    light = 1.0f - (away < 0.5f ? away : 1.0f - away) * (1.0f / 0.08f);
  }
  return mix(kGround, kBand, smoothstep(light * 1.5f));
}

}  // namespace tree
