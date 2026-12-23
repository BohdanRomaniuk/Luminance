#include "tree/settings.h"

#include <cstring>

#include "tree/effects.h"
#include "tree/led_map.h"

namespace tree {

namespace {

// The ranges in settings.h must match the lists they count.
#define X(name, key, lowest, highest, initial) constexpr int32_t kHighest##name = highest;
TREE_SETTINGS(X)
#undef X
static_assert(kHighestEffect == kEffectCount - 1, "update the range of Setting::Effect in settings.h");
static_assert(kHighestFavourites == (int32_t(1) << kEffectCount) - 1, "a bit for each effect");
static_assert(kHighestLeds == kMaxLeds, "update the range of Setting::Leds in settings.h");

const SettingInfo kInfo[kSettingCount] = {
#define X(name, key, lowest, highest, initial) {key, lowest, highest, initial},
    TREE_SETTINGS(X)
#undef X
};

}  // namespace

const SettingInfo& settingInfo(Setting setting) { return kInfo[uint8_t(setting)]; }

Setting settingByKey(const char* key) {
  for (uint8_t i = 0; i < kSettingCount; ++i) {
    if (std::strcmp(kInfo[i].key, key) == 0) return Setting(i);
  }
  return Setting::Count;
}

Settings::Settings() {
  for (uint8_t i = 0; i < kSettingCount; ++i) values_[i] = kInfo[i].initial;
}

bool Settings::set(Setting setting, int32_t value) {
  const SettingInfo& info = settingInfo(setting);
  if (value < info.lowest) value = info.lowest;
  if (value > info.highest) value = info.highest;
  int32_t& stored = values_[uint8_t(setting)];
  if (stored == value) return false;
  stored = value;
  return true;
}

OrderOffsets orderOffsets(ColorOrder order) {
  switch (order) {
    case ColorOrder::RGB: return {0, 1, 2};
    case ColorOrder::GRB: return {1, 0, 2};
    case ColorOrder::BRG: return {1, 2, 0};
    case ColorOrder::RBG: return {0, 2, 1};
    case ColorOrder::GBR: return {2, 0, 1};
    case ColorOrder::BGR: return {2, 1, 0};
  }
  return {1, 0, 2};
}

bool parseInt(const char* text, int32_t& value) {
  if (text == nullptr) return false;
  const bool negative = *text == '-';
  if (negative) ++text;
  if (*text == '\0') return false;

  int32_t result = 0;
  int digits = 0;
  for (; *text != '\0'; ++text, ++digits) {
    if (*text < '0' || *text > '9' || digits >= 9) return false;  // 9 digits always fit
    result = result * 10 + (*text - '0');
  }
  value = negative ? -result : result;
  return true;
}

}  // namespace tree
