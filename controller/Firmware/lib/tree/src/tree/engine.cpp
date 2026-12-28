#include "tree/engine.h"

#include <cmath>
#include <cstring>

#include "tree/noise.h"

namespace tree {

namespace {

constexpr float kFadeS = 0.8f;             // from dark to fully on
constexpr Color kWhite{255.0f, 190.0f, 130.0f};
constexpr float kOverlayBrightness = 0.5f;  // of LEDs that stand alone; the limiter guards the rest

}  // namespace

bool withinHours(int32_t minute, int32_t start, int32_t end) {
  if (start == end) return true;
  if (start < end) return minute >= start && minute < end;
  return minute >= start || minute < end;
}

Engine::Engine() {
  for (uint8_t i = 0; i < kEffectCount; ++i) params_[i] = initialParams(EffectId(i));
  setText("Merry Christmas!");
  to_.effect = EffectId(settings_.get(Setting::Effect));
  guessMap();
}

void Engine::apply(const Settings& settings, uint32_t nowMs) {
  const bool newEffect = settings.get(Setting::Effect) != settings_.get(Setting::Effect);
  const bool newString = settings.get(Setting::Leds) != settings_.get(Setting::Leds) ||
                         settings.get(Setting::Windings) != settings_.get(Setting::Windings);
  const bool timerChanged = settings.get(Setting::Timer) != settings_.get(Setting::Timer) ||
                            settings.get(Setting::TimerOn) != settings_.get(Setting::TimerOn) ||
                            settings.get(Setting::TimerOff) != settings_.get(Setting::TimerOff);
  settings_ = settings;
  if (newString && map_.id() == 0) guessMap();
  if (newEffect) start(EffectId(settings_.get(Setting::Effect)), nowMs);
  if (timerChanged) timerWants_ = -1;  // the new times count at once
}

void Engine::setParam(EffectId effect, uint8_t index, int32_t value) {
  const EffectInfo& info = effectInfo(effect);
  if (uint8_t(effect) >= kEffectCount || index >= info.paramCount) return;
  params_[uint8_t(effect)].value[index] = limitParam(info.params[index], value);
}

void Engine::setText(const char* text) {
  // Cut at the end of a character: one of several bytes must not lose its tail.
  size_t length = std::strlen(text);
  if (length >= sizeof text_) {
    length = sizeof text_ - 1;
    while (length > 0 && (uint8_t(text[length]) & 0xC0) == 0x80) --length;
  }
  std::memcpy(text_, text, length);
  text_[length] = '\0';
}

void Engine::showOverlay(Overlay overlay, uint16_t led, uint32_t nowMs, uint32_t forMs) {
  overlay_ = overlay;
  overlayLed_ = led;
  overlayStartMs_ = nowMs;
  overlayForMs_ = forMs;
}

void Engine::showDrawing(const Film& drawing, uint32_t nowMs, uint32_t forMs) {
  if (overlay_ != Overlay::Drawing) {  // one that changes while it is shown goes on where it was
    drawingRun_ = Running();
    drawingRun_.effect = EffectId::Film;
  }
  drawing_ = drawing;
  showOverlay(Overlay::Drawing, 0, nowMs, forMs);
}

int8_t Engine::filmWanted() const {
  if (overlay_ == Overlay::Drawing) return -1;  // it stands in front, and needs the memory
  if (to_.effect != EffectId::Film && !(blending_ && from_.effect == EffectId::Film)) return -1;
  return int8_t(params_[uint8_t(EffectId::Film)].value[kFilmSlotParam]);
}

void Engine::start(EffectId effect, uint32_t nowMs) {
  // In the middle of a blend the look that is seen less gives way.
  if (blend(nowMs) >= 0.5f) from_ = to_;
  to_.effect = effect;
  to_.clock = 0.0;
  to_.seed = hash32(nowMs ^ (++runs_ * 0x9E3779B9u));
  blendStartMs_ = nowMs;
  blending_ = true;
  shownSinceMs_ = nowMs;
}

float Engine::blend(uint32_t nowMs) const {
  const float blendMs = float(settings_.get(Setting::BlendMs));
  if (!blending_ || blendMs <= 0.0f) return 1.0f;
  return clamp01(float(nowMs - blendStartMs_) / blendMs);
}

void Engine::nextFavourite() {
  const uint32_t favourites = uint32_t(settings_.get(Setting::Favourites));
  uint8_t next = uint8_t(settings_.get(Setting::Effect));
  for (uint8_t i = 0; i < kEffectCount; ++i) {
    next = uint8_t((next + 1) % kEffectCount);
    if (((favourites >> next) & 1u) != 0) break;
  }
  settings_.set(Setting::Effect, next);
}

bool Engine::tick(const EngineInput& input) {
  bool changed = false;
  if (overlay_ != Overlay::None && input.nowMs - overlayStartMs_ >= overlayForMs_) overlay_ = Overlay::None;

  // The clock switches when it passes one of the two times. In between, the switch in the app
  // and on the page counts: lights turned off by hand at 20:00 stay off until tomorrow.
  clockKnown_ = input.localMinute >= 0;
  if (settings_.get(Setting::Timer) == 0) {
    timerWants_ = -1;
  } else if (clockKnown_) {
    const int8_t wants =
        withinHours(input.localMinute, settings_.get(Setting::TimerOn), settings_.get(Setting::TimerOff)) ? 1 : 0;
    if (wants != timerWants_) {
      timerWants_ = wants;
      changed |= settings_.set(Setting::On, wants);
    }
  }

  if (settings_.get(Setting::Rotate) == 0 || settings_.get(Setting::On) == 0) {
    shownSinceMs_ = input.nowMs;
  } else if (input.nowMs - shownSinceMs_ >= uint32_t(settings_.get(Setting::RotateS)) * 1000u) {
    const int32_t before = settings_.get(Setting::Effect);
    nextFavourite();
    shownSinceMs_ = input.nowMs;
    if (settings_.get(Setting::Effect) != before) {
      start(EffectId(settings_.get(Setting::Effect)), input.nowMs);
      changed = true;
    }
  }
  return changed;
}

Look Engine::look(const Running& running) const {
  Look look;
  look.effect = running.effect;
  look.param = params_[uint8_t(running.effect)].value;
  look.text = text_;
  look.film = &film_;
  look.t = float(running.clock);
  look.seed = running.seed;
  look.brightness = float(settings_.get(Setting::Brightness)) * 0.01f * power_.share();
  return look;
}

void Engine::advance(Running& running, float seconds) const {
  const float rate = clockRate(running.effect, params_[uint8_t(running.effect)]);
  double clock = running.clock + double(seconds) * double(rate);
  if (clock >= kEffectClockWrapS) clock -= kEffectClockWrapS;
  if (clock < 0.0) clock += kEffectClockWrapS;
  running.clock = clock;
}

void Engine::draw(uint32_t nowMs, uint8_t* rgb) {
  uint32_t elapsedMs = drawn_ ? nowMs - lastDrawMs_ : 0;
  if (elapsedMs > 250) elapsedMs = 250;  // after a scan the effects go on where they were
  lastDrawMs_ = nowMs;
  drawn_ = true;
  const float seconds = float(elapsedMs) * 0.001f;

  const size_t leds = map_.leds();
  PowerModel model;
  model.supplyMa = float(settings_.get(Setting::SupplyMa));

  if (overlay_ == Overlay::Drawing) {
    advance(drawingRun_, seconds);
    Look drawing = look(drawingRun_);
    drawing.film = &drawing_;
    renderer_.draw(map_, drawing, rgb);
    power_.limit(rgb, leds, model, elapsedMs);
    return;
  }
  if (overlay_ != Overlay::None) {
    drawOverlay(nowMs, rgb);
    power_.limit(rgb, leds, model, elapsedMs);
    return;
  }

  const float step = seconds / kFadeS;
  level_ = clamp01(settings_.get(Setting::On) != 0 ? level_ + step : level_ - step);
  advance(to_, seconds);
  if (blending_) advance(from_, seconds);
  if (level_ <= 0.0f) {
    std::memset(rgb, 0, leds * 3);
    power_.limit(rgb, leds, model, elapsedMs);
    blending_ = false;
    return;
  }

  const float arrived = blend(nowMs);
  if (arrived >= 1.0f) blending_ = false;
  // Squaring makes a fade look even to the eye, which is far more sensitive to changes at the
  // dark end than at the bright end.
  Look to = look(to_), from = look(from_);
  to.brightness *= level_ * level_;
  from.brightness *= level_ * level_;
  renderer_.draw(map_, from, to, smoothstep(arrived), rgb);
  power_.limit(rgb, leds, model, elapsedMs);
}

void Engine::drawOverlay(uint32_t nowMs, uint8_t* rgb) const {
  const float t = float(nowMs - overlayStartMs_) * 0.001f;
  const uint16_t leds = map_.leds();
  for (const LedPos& led : map_) {
    Color color{};
    switch (overlay_) {
      case Overlay::Band:
        color = scale(testBand(t, map_.shape(), led), kOverlayBrightness);
        break;
      case Overlay::Locate:
        // The neighbours on the string glow a little, which helps to follow the cable.
        if (led.index == overlayLed_) {
          color = scale(kWhite, t - float(floorInt(t * 1.5f)) / 1.5f < 0.45f ? 1.0f : 0.15f);
        } else if (led.index + 1 == overlayLed_ || led.index == overlayLed_ + 1) {
          color = {0.0f, 0.0f, 25.0f};
        } else {
          color = {0.0f, 0.0f, 2.0f};
        }
        break;
      case Overlay::Identify:
        color = scale(kWhite, 0.35f * (0.5f - 0.5f * std::cos(6.28318530718f * t)));
        break;
      case Overlay::Order:
        color = {4.0f, 4.0f, 4.0f};
        if (led.index + 1 == leds) color = {120.0f, 120.0f, 120.0f};
        if (led.index == 0) color = {120.0f, 0.0f, 0.0f};
        if (led.index == 1) color = {0.0f, 120.0f, 0.0f};
        if (led.index == 2) color = {0.0f, 0.0f, 120.0f};
        break;
      case Overlay::Drawing:
      case Overlay::None:
        break;
    }
    *rgb++ = toByte(color.r * power_.share(), led.index);
    *rgb++ = toByte(color.g * power_.share(), led.index);
    *rgb++ = toByte(color.b * power_.share(), led.index);
  }
}

EngineState Engine::state() const {
  EngineState state;
  state.on = settings_.get(Setting::On) != 0;
  state.effect = to_.effect;
  state.overlay = overlay_;
  state.powerLimited = power_.limited();
  state.estimatedMa = power_.estimatedMa();
  state.timerWaiting = settings_.get(Setting::Timer) != 0 && !clockKnown_;
  return state;
}

}  // namespace tree
