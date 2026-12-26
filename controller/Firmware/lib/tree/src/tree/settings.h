#pragma once

#include <cstddef>
#include <cstdint>

namespace tree {

// Every setting the user can change, in one table:
//   name in code, key used for storage and the web interface, lowest, highest, default.
// All settings are whole numbers; that keeps storing, checking and sending them to one
// small piece of code each. Keys must stay at 15 characters or fewer (storage limit).
#define TREE_SETTINGS(X)                                                                         \
  X(On,            "on",          0,   1,     1)     /* 0: dark                               */ \
  X(Effect,        "effect",      0,   22,    3)     /* see enum EffectId: Candy cane         */ \
  X(Brightness,    "brightness",  1,   100,   50)    /* percent                               */ \
  X(BlendMs,       "blendMs",     0,   5000,  1200)  /* one effect turning into the next      */ \
  X(Rotate,        "rotate",      0,   1,     0)     /* 1: the favourites one after another   */ \
  X(RotateS,       "rotateS",     5,   3600,  60)    /* seconds each one is shown             */ \
  X(Favourites,    "favourites",  0,   0x7FFFFF, 0xFFFFF) /* a bit for each effect; at first all but pictures and text */ \
  X(Timer,         "timer",       0,   1,     0)     /* 1: on and off at the times below      */ \
  X(TimerOn,       "timerOn",     0,   1439,  960)   /* minutes after midnight, local: 16:00  */ \
  X(TimerOff,      "timerOff",    0,   1439,  1380)  /* 23:00                                 */ \
  X(SupplyMa,      "supplyMa",    500, 20000, 3000)  /* mA the 5 V supply may give to string and controller */ \
  X(Leds,          "leds",        1,   600,   500)   /* LEDs on the string                    */ \
  X(ColorOrder,    "order",       0,   5,     1)     /* see enum ColorOrder: GRB              */ \
  X(PinLed,        "pinLed",      0,   39,    22)    /* GPIO number; which ones may be chosen: pins.h */ \
  X(Windings,      "windings",    1,   40,    10)    /* of the string round the tree, for the guess before the first scan */ \
  X(Alone,         "alone",       0,   1,     0)     /* 1: used without a home Wi-Fi          */ \

enum class Setting : uint8_t {
#define X(name, key, lowest, highest, initial) name,
  TREE_SETTINGS(X)
#undef X
  Count
};
constexpr uint8_t kSettingCount = uint8_t(Setting::Count);

struct SettingInfo {
  const char* key;
  int32_t lowest;
  int32_t highest;
  int32_t initial;
};
const SettingInfo& settingInfo(Setting setting);

// Setting with the given key, or Setting::Count if there is none.
Setting settingByKey(const char* key);

class Settings {
 public:
  Settings();  // every setting at its default

  int32_t get(Setting setting) const { return values_[uint8_t(setting)]; }

  // Store a value, pulled into the allowed range. Returns true if the setting changed.
  bool set(Setting setting, int32_t value);

 private:
  int32_t values_[kSettingCount];
};

// In which order the LEDs expect the three colours. WS2812B usually want green first, but
// strings with another order are sold under the same name.
enum class ColorOrder : uint8_t { RGB, GRB, BRG, RBG, GBR, BGR };
struct OrderOffsets {
  uint8_t red, green, blue;  // place of each colour among the 3 bytes of an LED
};
OrderOffsets orderOffsets(ColorOrder order);

// Read a whole number such as "-120". Returns false for anything else (empty text, extra
// characters, a number too large to be a setting).
bool parseInt(const char* text, int32_t& value);

}  // namespace tree
