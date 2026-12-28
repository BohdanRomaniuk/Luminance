// The table of settings, the colour orders and the pins.

#include <unity.h>

#include <cstring>
#include <initializer_list>

#include "tree/effects.h"
#include "tree/pins.h"
#include "tree/settings.h"

using namespace tree;

namespace {

void test_defaults_lie_in_their_ranges() {
  Settings settings;
  for (uint8_t i = 0; i < kSettingCount; ++i) {
    const SettingInfo& info = settingInfo(Setting(i));
    TEST_ASSERT_TRUE_MESSAGE(info.initial >= info.lowest && info.initial <= info.highest, info.key);
    TEST_ASSERT_TRUE_MESSAGE(std::strlen(info.key) <= 15, info.key);
    TEST_ASSERT_TRUE_MESSAGE(settingByKey(info.key) == Setting(i), info.key);
    TEST_ASSERT_EQUAL_INT32(info.initial, settings.get(Setting(i)));
  }
  TEST_ASSERT_TRUE(settingByKey("nonsense") == Setting::Count);
}

void test_values_are_pulled_into_range() {
  Settings settings;
  TEST_ASSERT_TRUE(settings.set(Setting::Brightness, 1000));
  TEST_ASSERT_EQUAL_INT32(100, settings.get(Setting::Brightness));
  TEST_ASSERT_FALSE(settings.set(Setting::Brightness, 100));
  TEST_ASSERT_TRUE(settings.set(Setting::Brightness, -5));
  TEST_ASSERT_EQUAL_INT32(1, settings.get(Setting::Brightness));
}

void test_reading_numbers() {
  int32_t value = 0;
  TEST_ASSERT_TRUE(parseInt("-120", value));
  TEST_ASSERT_EQUAL_INT32(-120, value);
  TEST_ASSERT_TRUE(parseInt("16711692", value));
  for (const char* text : {"", "-", "1.5", "12 ", "abc", "1234567890"}) TEST_ASSERT_FALSE_MESSAGE(parseInt(text, value), text);
  TEST_ASSERT_FALSE(parseInt(nullptr, value));
}

void test_every_colour_order_is_a_different_one() {
  const char* names[] = {"RGB", "GRB", "BRG", "RBG", "GBR", "BGR"};
  for (uint8_t i = 0; i < 6; ++i) {
    const OrderOffsets order = orderOffsets(ColorOrder(i));
    TEST_ASSERT_EQUAL_CHAR('R', names[i][order.red]);
    TEST_ASSERT_EQUAL_CHAR('G', names[i][order.green]);
    TEST_ASSERT_EQUAL_CHAR('B', names[i][order.blue]);
  }
}

void test_pins() {
  TEST_ASSERT_TRUE(ledPinAllowed(settingInfo(Setting::PinLed).initial));
  for (const int32_t pin : {0, 1, 2, 3, 6, 11, 12, 34, 39, 40, -1}) TEST_ASSERT_FALSE(ledPinAllowed(pin));
}

void test_effect_table() {
  for (uint8_t i = 0; i < kEffectCount; ++i) {
    const EffectInfo& info = effectInfo(EffectId(i));
    TEST_ASSERT_TRUE(effectByKey(info.key) == EffectId(i));
    TEST_ASSERT_TRUE(info.dims >= 1 && info.dims <= 3);
    TEST_ASSERT_TRUE(info.paramCount <= kMaxParams);
    for (uint8_t p = 0; p < info.paramCount; ++p) {
      const ParamInfo& param = info.params[p];
      TEST_ASSERT_TRUE_MESSAGE(param.initial >= param.lowest && param.initial <= param.highest, info.key);
      TEST_ASSERT_EQUAL_INT32(param.highest, limitParam(param, 0x7FFFFFFF));
      if (param.kind == ParamKind::Choice) {  // as many words as values
        int words = 1;
        for (const char* c = param.extra; *c != '\0'; ++c) words += *c == '|';
        TEST_ASSERT_EQUAL_INT32_MESSAGE(param.highest + 1, words, info.key);
      }
      for (uint8_t q = 0; q < p; ++q) TEST_ASSERT_TRUE(std::strcmp(param.key, info.params[q].key) != 0);
    }
  }
  TEST_ASSERT_TRUE(effectByKey("nonsense") == EffectId::Count);
}

}  // namespace

void setUp() {}
void tearDown() {}

int main() {
  UNITY_BEGIN();
  RUN_TEST(test_defaults_lie_in_their_ranges);
  RUN_TEST(test_values_are_pulled_into_range);
  RUN_TEST(test_reading_numbers);
  RUN_TEST(test_every_colour_order_is_a_different_one);
  RUN_TEST(test_pins);
  RUN_TEST(test_effect_table);
  return UNITY_END();
}
