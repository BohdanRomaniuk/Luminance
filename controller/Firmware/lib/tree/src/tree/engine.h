#pragma once

#include <cstddef>
#include <cstdint>

#include "tree/effects.h"
#include "tree/led_map.h"
#include "tree/renderer.h"
#include "tree/settings.h"

namespace tree {

// Pictures that serve a purpose of their own and stand in front of the effects for a while.
enum class Overlay : uint8_t {
  None,
  Band,      // a band of light rises, then goes once round: is the map right?
  Locate,    // one LED bright, all others almost dark: where is number n?
  Identify,  // all LEDs breathe in white: which of several trees is this one?
  Order,     // first LED red, second green, third blue, last one white: colour order and number of LEDs
  Drawing,   // the picture that is just being drawn in the app, laid on the tree like the stored ones
};

struct EngineInput {
  uint32_t nowMs = 0;
  int16_t localMinute = -1;  // minutes after midnight; -1 while the time is not known
};

struct EngineState {
  bool on = false;
  EffectId effect = EffectId::Solid;  // the one that is shown (or would be, while off)
  Overlay overlay = Overlay::None;
  bool powerLimited = false;
  float estimatedMa = 0.0f;
  bool timerWaiting = false;          // the timer is on but the time is not known yet
};

// Decides what the tree shows and draws it: effects, blending from one to the next, on and
// off by hand or by the clock, going round the favourites. Knows nothing of the hardware;
// time comes in as a number.
class Engine {
 public:
  Engine();

  const Settings& settings() const { return settings_; }
  // Take over changed settings. Switching to another effect blends into it.
  void apply(const Settings& settings, uint32_t nowMs);

  // The sliders of each effect.
  const ParamValues& params(EffectId effect) const { return params_[uint8_t(effect)]; }
  void setParam(EffectId effect, uint8_t index, int32_t value);
  const char* text() const { return text_; }
  void setText(const char* text);

  // The user's own pictures are in files. The engine says which one it needs now (-1: none), and is
  // given it as soon as it has been read; until then its place stays ground.
  int8_t filmWanted() const;
  void setFilm(const Film& film) { film_ = film; }

  // The positions of the LEDs. guessMap() is used while there is no scan.
  const LedMap& map() const { return map_; }
  void guessMap() { map_.guess(uint16_t(settings_.get(Setting::Leds)), uint8_t(settings_.get(Setting::Windings))); }
  MapError loadMap(const uint8_t* file, size_t length) {
    return map_.load(file, length, uint16_t(settings_.get(Setting::Leds)));
  }

  void showOverlay(Overlay overlay, uint16_t led, uint32_t nowMs, uint32_t forMs);
  void showDrawing(const Film& drawing, uint32_t nowMs, uint32_t forMs);

  // Timer and favourites. Returns true if this changed a setting (on, effect) that has to be stored.
  bool tick(const EngineInput& input);

  // Draws the picture for this moment into `rgb`, 3 bytes for each LED of the map.
  void draw(uint32_t nowMs, uint8_t* rgb);

  EngineState state() const;

 private:
  struct Running {
    EffectId effect = EffectId::Solid;
    double clock = 0.0;
    uint32_t seed = 0;
  };
  Look look(const Running& running) const;
  void advance(Running& running, float seconds) const;
  void start(EffectId effect, uint32_t nowMs);
  float blend(uint32_t nowMs) const;  // 0: still the effect before, 1: arrived at the new one
  void nextFavourite();
  void drawOverlay(uint32_t nowMs, uint8_t* rgb) const;

  Settings settings_;
  ParamValues params_[kEffectCount];
  char text_[kMaxTextBytes] = "";
  Film film_;
  LedMap map_;
  Renderer renderer_;
  PowerLimiter power_;

  Running from_, to_;
  uint32_t blendStartMs_ = 0;
  bool blending_ = false;
  float level_ = 0.0f;  // 0 dark, 1 fully on; glides, so the tree never snaps on or off
  uint32_t lastDrawMs_ = 0;
  bool drawn_ = false;
  uint32_t runs_ = 0;

  Overlay overlay_ = Overlay::None;
  uint16_t overlayLed_ = 0;
  uint32_t overlayStartMs_ = 0, overlayForMs_ = 0;
  Film drawing_;
  Running drawingRun_;

  uint32_t shownSinceMs_ = 0;  // for the favourites
  int8_t timerWants_ = -1;     // what the clock asked for last: 0 off, 1 on, -1 not known
  bool clockKnown_ = false;
};

// Whether `minute` lies in the hours from `start` to `end`, which may run past midnight.
// Equal times mean the whole day.
bool withinHours(int32_t minute, int32_t start, int32_t end);

}  // namespace tree
