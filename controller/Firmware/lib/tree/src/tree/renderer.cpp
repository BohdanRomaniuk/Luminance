#pragma GCC optimize("O2")  // the ESP32 build asks for small code everywhere else

#include "tree/renderer.h"

namespace tree {

uint8_t toByte(float value, uint16_t led) {
  if (value < 1.0f) return value >= 0.5f ? 1 : 0;  // no lone lit LEDs at the tail of a fade
  if (value >= 255.0f) return 255;
  return uint8_t(value + float((uint32_t(led) * 2654435769U) >> 8) * (1.0f / 16777216.0f));
}

namespace {

FrameInfo frameOf(const LedMap& map, const Look& look) {
  FrameInfo frame;
  frame.t = look.t;
  frame.seed = look.seed;
  frame.map = &map;
  frame.param = look.param;
  frame.text = look.text;
  frame.film = look.film;
  return frame;
}

}  // namespace

void Renderer::draw(const LedMap& map, const Look& look, uint8_t* rgb) { draw(map, look, look, 1.0f, rgb); }

void Renderer::draw(const LedMap& map, const Look& from, const Look& to, float blend, uint8_t* rgb) {
  blend = clamp01(blend);
  const float fromShare = (1.0f - blend) * clamp01(from.brightness), toShare = blend * clamp01(to.brightness);
  const FrameInfo fromFrame = frameOf(map, from), toFrame = frameOf(map, to);
  if (fromShare > 0.0f) prepareScene(from.effect, fromFrame, from_);
  if (toShare > 0.0f) prepareScene(to.effect, toFrame, to_);

  for (const LedPos& led : map) {
    Color color{};
    if ((led.flags & kOff) == 0) {
      if (toShare > 0.0f) color = scale(effectColor(to.effect, toFrame, to_, led), toShare);
      if (fromShare > 0.0f) color = add(color, scale(effectColor(from.effect, fromFrame, from_, led), fromShare));
    }
    *rgb++ = toByte(color.r, led.index);
    *rgb++ = toByte(color.g, led.index);
    *rgb++ = toByte(color.b, led.index);
  }
}

void PowerLimiter::limit(uint8_t* rgb, size_t leds, const PowerModel& model, uint32_t elapsedMs) {
  const size_t bytes = leds * 3;
  const float maPerUnit = model.ledFullMa / (3.0f * 255.0f);
  const float fixedMa = model.controllerMa + float(leds) * model.ledIdleMa;
  const float budgetMa = model.supplyMa > fixedMa ? model.supplyMa - fixedMa : 0.0f;

  uint32_t sum = 0;
  for (size_t i = 0; i < bytes; ++i) sum += rgb[i];
  const float lightMa = float(sum) * maPerUnit;

  if (lightMa > budgetMa) {
    // Dim in 16-bit fixed point and round down, so the result can only be under the budget.
    const float down = budgetMa / lightMa;
    const uint32_t factor = uint32_t(down * 65536.0f);
    sum = 0;
    for (size_t i = 0; i < bytes; ++i) {
      rgb[i] = uint8_t((uint32_t(rgb[i]) * factor) >> 16);
      sum += rgb[i];
    }
    share_ *= down;
    if (share_ < 0.01f) share_ = 0.01f;
  } else if (share_ < 1.0f) {
    // Room again: a tenth of the missing brightness every 100 ms, never more than fits now.
    float fits = lightMa > 0.0f ? share_ * budgetMa / lightMa : 1.0f;
    if (fits > 1.0f) fits = 1.0f;
    const float step = clamp01(float(elapsedMs) * (0.1f / 100.0f));
    share_ += (fits - share_) * step;
    if (share_ > 0.995f) share_ = 1.0f;
  }
  estimatedMa_ = fixedMa + float(sum) * maPerUnit;
}

uint8_t safeLevel(uint16_t leds, const PowerModel& model) {
  const float spareMa = model.supplyMa - model.controllerMa - float(leds) * model.ledIdleMa;
  const float fullMa = float(leds) * model.ledFullMa / 3.0f;
  if (spareMa <= 0.0f) return 1;
  if (spareMa >= fullMa) return 255;
  const float level = 255.0f * spareMa / fullMa;
  return level < 1.0f ? 1 : uint8_t(level);
}

}  // namespace tree
