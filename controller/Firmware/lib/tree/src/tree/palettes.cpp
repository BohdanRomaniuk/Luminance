#pragma GCC optimize("O2")  // the ESP32 build asks for small code everywhere else

#include "tree/palettes.h"

#include <cstddef>

#include "tree/noise.h"

namespace tree {

namespace {

// Colours at ascending positions from 0 to 1, blended in between.
struct Stop {
  float at;
  Color color;
};

// A division costs the ESP32 about 30 instructions more than a multiplication, so 1 / span is
// worked out by the compiler together with the table.
template <size_t N>
struct Table {
  Stop stop[N];
  float perUnit[N];
};

template <size_t N>
constexpr Table<N> table(const Stop (&stops)[N]) {
  Table<N> t{};
  for (size_t i = 0; i < N; ++i) {
    t.stop[i] = stops[i];
    t.perUnit[i] = i == 0 ? 0.0f : 1.0f / (stops[i].at - stops[i - 1].at);
  }
  return t;
}

// The first two are FastLED's RainbowColors_p and PartyColors_p, which the first Luminance
// sketch used: 16 colours each, with the first one again at the end so that they join up.
constexpr Stop kRainbowStops[] = {
    {0.0f / 16, {255, 0, 0}},   {1.0f / 16, {213, 42, 0}},   {2.0f / 16, {171, 85, 0}},
    {3.0f / 16, {171, 127, 0}}, {4.0f / 16, {171, 171, 0}},  {5.0f / 16, {86, 213, 0}},
    {6.0f / 16, {0, 255, 0}},   {7.0f / 16, {0, 213, 42}},   {8.0f / 16, {0, 171, 85}},
    {9.0f / 16, {0, 86, 170}},  {10.0f / 16, {0, 0, 255}},   {11.0f / 16, {42, 0, 213}},
    {12.0f / 16, {85, 0, 171}}, {13.0f / 16, {127, 0, 129}}, {14.0f / 16, {171, 0, 85}},
    {15.0f / 16, {213, 0, 43}}, {16.0f / 16, {255, 0, 0}}};
constexpr Stop kPartyStops[] = {
    {0.0f / 16, {85, 0, 171}},   {1.0f / 16, {132, 0, 124}}, {2.0f / 16, {181, 0, 75}},
    {3.0f / 16, {229, 0, 27}},   {4.0f / 16, {232, 23, 0}},  {5.0f / 16, {184, 71, 0}},
    {6.0f / 16, {171, 119, 0}},  {7.0f / 16, {171, 171, 0}}, {8.0f / 16, {171, 85, 0}},
    {9.0f / 16, {221, 34, 0}},   {10.0f / 16, {242, 0, 14}}, {11.0f / 16, {194, 0, 62}},
    {12.0f / 16, {143, 0, 113}}, {13.0f / 16, {95, 0, 161}}, {14.0f / 16, {47, 0, 208}},
    {15.0f / 16, {0, 7, 249}},   {16.0f / 16, {85, 0, 171}}};
constexpr Stop kChristmasStops[] = {
    {0.0f, {255, 0, 8}},    {0.10f, {255, 0, 8}},     {0.25f, {255, 110, 0}}, {0.45f, {0, 170, 16}},
    {0.58f, {0, 170, 16}},  {0.75f, {255, 170, 90}},  {0.84f, {255, 170, 90}}, {1.0f, {255, 0, 8}}};
constexpr Stop kCandyCaneStops[] = {
    {0.0f, {255, 0, 12}}, {0.36f, {255, 0, 12}}, {0.5f, {255, 190, 130}}, {0.86f, {255, 190, 130}},
    {1.0f, {255, 0, 12}}};
// Gradients of the first sketch. Emerald: its near-black end lifted to a dark green.
constexpr Stop kEmeraldStops[] = {
    {0.0f, {97, 255, 1}}, {101.0f / 255, {47, 133, 1}}, {178.0f / 255, {16, 64, 2}}, {1.0f, {8, 50, 4}}};
constexpr Stop kSunsetStops[] = {
    {0.0f, {120, 0, 0}},          {22.0f / 255, {179, 22, 0}},   {51.0f / 255, {255, 104, 0}},
    {85.0f / 255, {167, 22, 18}}, {135.0f / 255, {100, 0, 103}}, {198.0f / 255, {16, 0, 130}},
    {1.0f, {0, 0, 160}}};
constexpr Stop kPinkSplashStops[] = {
    {0.0f, {229, 1, 1}},     {0.18f, {242, 4, 63}}, {0.42f, {255, 12, 255}}, {0.50f, {249, 81, 252}},
    {0.58f, {255, 11, 235}}, {0.82f, {244, 5, 68}}, {1.0f, {232, 1, 5}}};
// Landscape: the sudden edge between grass and sky spread into a blend.
constexpr Stop kLandscapeStops[] = {
    {0.0f, {15, 115, 5}},     {0.30f, {79, 213, 1}},   {0.42f, {126, 211, 47}}, {0.62f, {188, 209, 247}},
    {0.72f, {144, 182, 205}}, {0.86f, {59, 117, 250}}, {1.0f, {1, 37, 192}}};
constexpr Stop kLagoonStops[] = {
    {0.0f, {0, 0, 255}}, {63.0f / 255, {0, 55, 255}}, {127.0f / 255, {0, 255, 255}},
    {191.0f / 255, {42, 255, 45}}, {1.0f, {255, 255, 0}}};
constexpr Stop kVioletStops[] = {
    {0.0f, {247, 176, 247}},    {48.0f / 255, {255, 136, 255}}, {89.0f / 255, {220, 29, 226}},
    {160.0f / 255, {7, 82, 178}}, {216.0f / 255, {1, 124, 109}},  {1.0f, {1, 124, 109}}};
constexpr Stop kNorthernStops[] = {
    {0.0f, {0, 24, 40}}, {0.28f, {0, 130, 60}}, {0.52f, {40, 255, 100}}, {0.75f, {0, 160, 150}},
    {1.0f, {96, 16, 170}}};
constexpr Stop kFrostStops[] = {
    {0.0f, {0, 0, 139}}, {0.45f, {0, 0, 255}}, {0.72f, {135, 206, 235}}, {0.86f, {173, 216, 230}},
    {1.0f, {255, 255, 255}}};
constexpr Stop kFireStops[] = {
    {0.0f, {0, 0, 0}}, {0.25f, {110, 8, 0}}, {0.5f, {235, 50, 0}}, {0.75f, {255, 130, 8}},
    {1.0f, {255, 215, 120}}};
constexpr Stop kCandleStops[] = {
    {0.0f, {120, 30, 2}}, {0.4f, {255, 90, 10}}, {0.75f, {255, 140, 40}}, {1.0f, {255, 190, 110}}};
constexpr Stop kBlueYellowStops[] = {
    {0.0f, {0, 64, 220}}, {0.40f, {0, 64, 220}}, {0.5f, {255, 170, 0}}, {0.90f, {255, 170, 0}},
    {1.0f, {0, 64, 220}}};

constexpr auto kRainbow = table(kRainbowStops);
constexpr auto kParty = table(kPartyStops);
constexpr auto kChristmas = table(kChristmasStops);
constexpr auto kCandyCane = table(kCandyCaneStops);
constexpr auto kEmerald = table(kEmeraldStops);
constexpr auto kSunset = table(kSunsetStops);
constexpr auto kPinkSplash = table(kPinkSplashStops);
constexpr auto kLandscape = table(kLandscapeStops);
constexpr auto kLagoon = table(kLagoonStops);
constexpr auto kViolet = table(kVioletStops);
constexpr auto kNorthern = table(kNorthernStops);
constexpr auto kFrost = table(kFrostStops);
constexpr auto kFire = table(kFireStops);
constexpr auto kCandle = table(kCandleStops);
constexpr auto kBlueYellow = table(kBlueYellowStops);

struct Palette {
  PaletteInfo info;
  const Stop* stop;
  const float* perUnit;
  uint8_t stops;
  bool joinsUp;  // the first and the last colour are the same
};

template <size_t N>
constexpr Palette palette(const char* key, const char* name, const Table<N>& t, bool joinsUp) {
  return {{key, name}, t.stop, t.perUnit, uint8_t(N), joinsUp};
}

constexpr Palette kPalettes[] = {
    palette("rainbow", "Rainbow", kRainbow, true),
    palette("party", "Party", kParty, true),
    palette("christmas", "Christmas", kChristmas, true),
    palette("candycane", "Red and white", kCandyCane, true),
    palette("emerald", "Emerald", kEmerald, false),
    palette("sunset", "Sunset", kSunset, false),
    palette("pinksplash", "Pink splash", kPinkSplash, false),
    palette("landscape", "Landscape", kLandscape, false),
    palette("lagoon", "Lagoon", kLagoon, false),
    palette("violet", "Violet", kViolet, false),
    palette("northern", "Northern lights", kNorthern, false),
    palette("frost", "Frost", kFrost, false),
    palette("fire", "Fire", kFire, false),
    palette("candle", "Candle", kCandle, false),
    palette("blueyellow", "Blue and yellow", kBlueYellow, true),
};
static_assert(sizeof(kPalettes) / sizeof(kPalettes[0]) == kPaletteCount, "one line per palette");

const Palette& at(PaletteId id) { return kPalettes[uint8_t(id) < kPaletteCount ? uint8_t(id) : 0]; }

Color colorAt(const Palette& p, float x) {
  if (x <= p.stop[0].at) return p.stop[0].color;
  for (uint8_t i = 1; i < p.stops; ++i) {
    if (x <= p.stop[i].at) {
      return mix(p.stop[i - 1].color, p.stop[i].color, (x - p.stop[i - 1].at) * p.perUnit[i]);
    }
  }
  return p.stop[p.stops - 1].color;
}

}  // namespace

const PaletteInfo& paletteInfo(PaletteId id) { return at(id).info; }

Color paletteAt(PaletteId id, float x) { return colorAt(at(id), x); }

Color paletteCycle(PaletteId id, float x) {
  const Palette& p = at(id);
  const float f = wrap01(x);
  if (p.joinsUp) return colorAt(p, f);
  return colorAt(p, f < 0.5f ? 2.0f * f : 2.0f - 2.0f * f);
}

}  // namespace tree
