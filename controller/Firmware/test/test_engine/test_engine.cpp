// What the tree shows over time: blending, fading, the timer, the favourites, the limit of the
// power supply, and the pictures with a purpose.

#include <unity.h>

#include <cstring>
#include <new>

#include "tree/engine.h"

using namespace tree;

namespace {

Engine engine;
uint8_t rgb[size_t(kMaxLeds) * 3];
uint32_t now = 0;

void fresh(uint16_t leds = 100) {
  engine.~Engine();
  new (&engine) Engine();
  now = 1000;
  Settings settings = engine.settings();
  settings.set(Setting::Leds, leds);
  engine.apply(settings, now);
}

void change(Setting setting, int32_t value) {
  Settings settings = engine.settings();
  settings.set(setting, value);
  engine.apply(settings, now);
}

bool run(uint32_t ms, int16_t minute = -1) {
  bool changed = false;
  for (uint32_t passed = 0; passed < ms; passed += 20) {
    now += 20;
    changed |= engine.tick({now, minute});
    engine.draw(now, rgb);
  }
  return changed;
}

uint32_t light() {
  uint32_t sum = 0;
  for (size_t i = 0; i < size_t(engine.map().leds()) * 3; ++i) sum += rgb[i];
  return sum;
}

void solid(int32_t color) {
  engine.setParam(EffectId::Solid, 1, color);
  engine.setParam(EffectId::Solid, 2, 0);
  change(Setting::Effect, int32_t(EffectId::Solid));
}

void test_fades_on_and_off() {
  fresh();
  solid(0x808080);
  engine.draw(now, rgb);
  TEST_ASSERT_EQUAL_UINT32(0, light());  // never a flash at power-up
  run(400);
  const uint32_t half = light();
  run(2000);
  const uint32_t full = light();
  TEST_ASSERT_TRUE(half > 0 && half < full);
  TEST_ASSERT_UINT8_WITHIN(1, 64, rgb[0]);  // 128 at 50 percent
  change(Setting::On, 0);
  run(200);
  TEST_ASSERT_TRUE(light() > 0 && light() < full);
  run(1000);
  TEST_ASSERT_EQUAL_UINT32(0, light());
}

void test_one_effect_blends_into_the_next() {
  fresh();
  solid(0xC80000);
  run(3000);
  TEST_ASSERT_UINT8_WITHIN(1, 100, rgb[0]);
  engine.setParam(EffectId::Twinkle, 2, 0x0000C8);  // only its ground
  engine.setParam(EffectId::Twinkle, 3, 5);
  change(Setting::Effect, int32_t(EffectId::Twinkle));
  uint8_t before = rgb[0];
  for (int i = 0; i < 60; ++i) {
    run(20);
    TEST_ASSERT_TRUE_MESSAGE(rgb[0] <= before + 1 && before - rgb[0] < 12, "no jump");
    before = rgb[0];
  }
  TEST_ASSERT_TRUE(engine.state().effect == EffectId::Twinkle);
}

// Somebody looks through the effects faster than they blend.
void test_a_change_during_a_blend_does_not_bring_back_the_old_effect() {
  for (uint32_t after = 300; after <= 900; after += 600) {  // of 1200 ms
    fresh();
    solid(0xC80000);
    run(3000);
    engine.setParam(EffectId::Twinkle, 2, 0x0000C8);
    engine.setParam(EffectId::Twinkle, 3, 5);
    engine.setParam(EffectId::Film, 2, 0);  // without a picture: dark
    change(Setting::Effect, int32_t(EffectId::Twinkle));
    run(after);
    const uint8_t red = rgb[0], blue = rgb[2];
    TEST_ASSERT_TRUE(after < 600 ? red > blue : blue > red);
    change(Setting::Effect, int32_t(EffectId::Film));
    run(20);
    TEST_ASSERT_UINT8_WITHIN(20, red, rgb[0]);
    TEST_ASSERT_UINT8_WITHIN(20, blue, rgb[2]);
    run(1200);
    TEST_ASSERT_EQUAL_UINT32(0, light());
  }
}

void test_timer_switches_at_its_times() {
  fresh();
  change(Setting::Timer, 1);  // 16:00 to 23:00
  TEST_ASSERT_FALSE(run(100, -1));
  TEST_ASSERT_TRUE(engine.state().timerWaiting);
  TEST_ASSERT_TRUE(engine.state().on);  // without a clock nothing is switched
  TEST_ASSERT_TRUE(run(100, 15 * 60));
  TEST_ASSERT_FALSE(engine.state().on);
  TEST_ASSERT_TRUE(run(100, 16 * 60));
  TEST_ASSERT_TRUE(engine.state().on);
  change(Setting::On, 0);  // by hand
  TEST_ASSERT_FALSE(run(100, 20 * 60));
  TEST_ASSERT_FALSE(engine.state().on);  // stays off ...
  run(100, 23 * 60);
  run(100, 15 * 60 + 59);
  TEST_ASSERT_TRUE(run(100, 16 * 60));  // ... until the next day
  TEST_ASSERT_TRUE(engine.state().on);
}

void test_hours_past_midnight() {
  TEST_ASSERT_TRUE(withinHours(23 * 60, 16 * 60, 60));
  TEST_ASSERT_TRUE(withinHours(30, 16 * 60, 60));
  TEST_ASSERT_FALSE(withinHours(60, 16 * 60, 60));
  TEST_ASSERT_TRUE(withinHours(500, 300, 300));
}

void test_favourites_take_turns() {
  fresh();
  change(Setting::Favourites, (1 << int(EffectId::Solid)) | (1 << int(EffectId::Fire)) | (1 << int(EffectId::Text)));
  change(Setting::Effect, int32_t(EffectId::Solid));
  change(Setting::RotateS, 5);
  change(Setting::Rotate, 1);
  TEST_ASSERT_TRUE(run(5100));
  TEST_ASSERT_TRUE(engine.state().effect == EffectId::Fire);
  run(5000);
  TEST_ASSERT_TRUE(engine.state().effect == EffectId::Text);
  run(5000);
  TEST_ASSERT_TRUE(engine.state().effect == EffectId::Solid);
  change(Setting::Favourites, 0);  // none chosen: all of them
  run(5000);
  TEST_ASSERT_TRUE(engine.state().effect == EffectId::Solid || engine.state().effect == EffectId::Gradient);
}

void test_at_first_all_effects_but_the_pictures_are_favourites() {
  const uint32_t favourites = uint32_t(Settings().get(Setting::Favourites));
  for (uint8_t i = 0; i < kEffectCount; ++i) {
    const EffectId effect = EffectId(i);
    const bool shows = effect == EffectId::Picture || effect == EffectId::Text || effect == EffectId::Film;
    TEST_ASSERT_EQUAL_MESSAGE(shows ? 0 : 1, (favourites >> i) & 1u, effectInfo(effect).key);
  }
}

void test_the_supply_is_not_overloaded_and_nothing_pumps() {
  fresh(500);
  change(Setting::SupplyMa, 2000);
  change(Setting::Brightness, 100);
  solid(0xFFFFFF);
  uint32_t before = 0;
  for (int i = 0; i < 500; ++i) {
    run(20);
    const float ma = 150.0f + 500.0f + float(light()) * 55.0f / 765.0f;
    TEST_ASSERT_TRUE(ma <= 2000.0f);
    TEST_ASSERT_FLOAT_WITHIN(2.0f, ma, engine.state().estimatedMa);
    if (i > 200) TEST_ASSERT_UINT32_WITHIN(before / 50, before, light());
    before = light();
  }
  TEST_ASSERT_TRUE(engine.state().powerLimited);
  TEST_ASSERT_TRUE_MESSAGE(engine.state().estimatedMa > 1800.0f, "the supply is used well");
  solid(0x200000);
  run(5000);
  TEST_ASSERT_FALSE(engine.state().powerLimited);
  TEST_ASSERT_UINT8_WITHIN(1, 32, rgb[0]);
}

void test_speed_never_makes_a_pattern_jump() {
  fresh();
  engine.setParam(EffectId::ColorWaves, 0, 100);
  change(Setting::Effect, int32_t(EffectId::ColorWaves));
  run(100000);
  uint8_t before[300];
  std::memcpy(before, rgb, 300);
  engine.setParam(EffectId::ColorWaves, 0, -300);
  run(20);
  for (int i = 0; i < 300; ++i) TEST_ASSERT_UINT8_WITHIN(8, before[i], rgb[i]);
}

void test_an_overlay_ends_by_itself() {
  fresh();
  change(Setting::On, 0);
  run(2000);
  engine.showOverlay(Overlay::Locate, 40, now, 10000);
  run(20);
  uint8_t brightest = 0, at = 0;
  for (uint8_t i = 0; i < 100; ++i) {
    if (rgb[i * 3] > brightest) brightest = rgb[i * 3], at = i;
  }
  TEST_ASSERT_EQUAL_UINT8(40, at);
  run(9000);
  TEST_ASSERT_TRUE(engine.state().overlay == Overlay::Locate);
  run(1100);
  TEST_ASSERT_TRUE(engine.state().overlay == Overlay::None);
  TEST_ASSERT_EQUAL_UINT32(0, light());

  engine.showOverlay(Overlay::Order, 0, now, 1000);
  run(20);
  TEST_ASSERT_TRUE(rgb[0] > 100 && rgb[1] == 0);
  TEST_ASSERT_TRUE(rgb[4] > 100 && rgb[3] == 0);
  TEST_ASSERT_TRUE(rgb[8] > 100 && rgb[7] == 0);
  TEST_ASSERT_TRUE(rgb[297] > 100 && rgb[298] > 100 && rgb[299] > 100);
}

void test_band_rises() {
  fresh(200);
  engine.showOverlay(Overlay::Band, 0, now, 60000);
  float last = -1.0f;
  for (int i = 0; i < 9; ++i) {
    run(500);
    uint16_t at = 0;
    for (uint16_t k = 1; k < 200; ++k) {
      if (rgb[k * 3] > rgb[at * 3]) at = k;
    }
    TEST_ASSERT_TRUE(engine.map()[at].height > last);
    last = engine.map()[at].height;
  }
  TEST_ASSERT_TRUE(last > 0.8f);
}

void test_text_is_cut_between_letters() {
  char text[200];
  std::memset(text, 0, sizeof text);
  for (int i = 0; i < 60; ++i) std::strcat(text, "Ї");  // two bytes each
  engine.setText(text);
  TEST_ASSERT_EQUAL_UINT32(94, std::strlen(engine.text()));
  engine.setText("hello");
  TEST_ASSERT_EQUAL_STRING("hello", engine.text());
}

void test_params_are_limited() {
  engine.setParam(EffectId::CandyCane, 3, 100);
  TEST_ASSERT_EQUAL_INT32(6, engine.params(EffectId::CandyCane).value[3]);
  engine.setParam(EffectId::Solid, 7, 1);  // there is no such parameter
  TEST_ASSERT_EQUAL_INT32(0, engine.params(EffectId::Solid).value[7]);
}

void test_a_film_is_asked_for_only_while_it_shows() {
  fresh();
  solid(0x202020);
  run(3000);
  TEST_ASSERT_EQUAL_INT8(-1, engine.filmWanted());
  engine.setParam(EffectId::Film, kFilmSlotParam, 5);
  TEST_ASSERT_EQUAL_INT8(-1, engine.filmWanted());
  change(Setting::Effect, int32_t(EffectId::Film));
  TEST_ASSERT_EQUAL_INT8(5, engine.filmWanted());
  engine.setParam(EffectId::Film, 2, 0);  // a black ground
  run(3000);
  TEST_ASSERT_EQUAL_UINT32(0, light());  // the file has not been read yet
  engine.setFilm(Film(kSampleFilm));
  run(100);
  TEST_ASSERT_TRUE(light() > 1000);
  solid(0x202020);
  run(100);
  TEST_ASSERT_EQUAL_INT8(5, engine.filmWanted());  // still needed for blending into the next effect
  run(3000);
  TEST_ASSERT_EQUAL_INT8(-1, engine.filmWanted());
}

void test_a_drawing_stands_in_front_for_a_while() {
  fresh();
  engine.setParam(EffectId::Film, 2, 0);
  change(Setting::Effect, int32_t(EffectId::Film));
  run(3000);
  TEST_ASSERT_EQUAL_INT8(0, engine.filmWanted());
  TEST_ASSERT_EQUAL_UINT32(0, light());
  engine.showDrawing(Film(kSampleFilm), now, 2000);
  TEST_ASSERT_EQUAL_INT8(-1, engine.filmWanted());  // the memory is needed for the drawing
  run(100);
  TEST_ASSERT_TRUE(engine.state().overlay == Overlay::Drawing);
  TEST_ASSERT_TRUE(light() > 1000);
  uint8_t before[sizeof rgb];
  std::memcpy(before, rgb, sizeof rgb);
  for (int i = 0; i < 9; ++i) {  // drawn again and again: the snowman lifts his hat all the same
    run(200);
    engine.showDrawing(Film(kSampleFilm), now, 2000);
  }
  run(100);
  TEST_ASSERT_TRUE(std::memcmp(before, rgb, sizeof rgb) != 0);
  run(2000);
  TEST_ASSERT_TRUE(engine.state().overlay == Overlay::None);
  TEST_ASSERT_EQUAL_INT8(0, engine.filmWanted());
  TEST_ASSERT_EQUAL_UINT32(0, light());
}

}  // namespace

void setUp() {}
void tearDown() {}

int main() {
  UNITY_BEGIN();
  RUN_TEST(test_fades_on_and_off);
  RUN_TEST(test_one_effect_blends_into_the_next);
  RUN_TEST(test_a_change_during_a_blend_does_not_bring_back_the_old_effect);
  RUN_TEST(test_timer_switches_at_its_times);
  RUN_TEST(test_hours_past_midnight);
  RUN_TEST(test_favourites_take_turns);
  RUN_TEST(test_at_first_all_effects_but_the_pictures_are_favourites);
  RUN_TEST(test_the_supply_is_not_overloaded_and_nothing_pumps);
  RUN_TEST(test_speed_never_makes_a_pattern_jump);
  RUN_TEST(test_an_overlay_ends_by_itself);
  RUN_TEST(test_band_rises);
  RUN_TEST(test_text_is_cut_between_letters);
  RUN_TEST(test_params_are_limited);
  RUN_TEST(test_a_film_is_asked_for_only_while_it_shows);
  RUN_TEST(test_a_drawing_stands_in_front_for_a_while);
  return UNITY_END();
}
