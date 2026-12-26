// Scan mode: loading pictures, showing them, and answering only when the LEDs show them.

#include <unity.h>

#include <cstring>
#include <initializer_list>
#include <vector>

#include "tree/scan.h"

using namespace tree;

namespace {

Scan scan;
uint8_t rgb[size_t(kMaxLeds) * 3];
uint8_t answer[Scan::kAnswerBytes];
PowerModel power;

bool send(std::vector<uint8_t> message, uint32_t nowMs = 0) {
  return scan.message(message.data(), message.size(), nowMs);
}

std::vector<uint8_t> load(uint8_t picture, uint16_t leds, uint8_t (*color)(uint16_t led)) {
  std::vector<uint8_t> message(2 + scanPictureBytes(leds));
  message[0] = Scan::kLoad;
  message[1] = picture;
  for (uint16_t i = 0; i < leds; ++i) message[2 + (i >> 2)] |= uint8_t(color(i) << ((i & 3) * 2));
  return message;
}

void test_every_led_gets_its_colour() {
  for (uint16_t leds = 1; leds <= kMaxLeds; ++leds) {
    scan.begin(leds, power, 0);
    TEST_ASSERT_TRUE(send({Scan::kPalette, 0, 0, 0, 30, 0, 0, 0, 20, 0, 0, 0, 10}));
    TEST_ASSERT_TRUE(send(load(5, leds, [](uint16_t i) { return uint8_t((i * 7 + i / 5) % 4); })));
    TEST_ASSERT_TRUE(send({Scan::kShow, 5, 0x34, 0x12}));
    TEST_ASSERT_TRUE(scan.draw(rgb));
    for (uint16_t i = 0; i < leds; ++i) {
      const uint8_t color = uint8_t((i * 7 + i / 5) % 4);
      const uint8_t wanted[3] = {uint8_t(color == 1 ? 30 : 0), uint8_t(color == 2 ? 20 : 0), uint8_t(color == 3 ? 10 : 0)};
      if (std::memcmp(wanted, rgb + i * 3, 3) != 0) TEST_FAIL_MESSAGE("wrong colour");
    }
  }
}

void test_the_answer_waits_for_the_leds() {
  scan.begin(100, power, 0);
  TEST_ASSERT_TRUE(scan.draw(rgb));  // the scan starts in darkness ...
  scan.shown(1);
  TEST_ASSERT_FALSE(scan.takeAnswer(answer));  // ... which nobody asked for
  send(load(1, 100, [](uint16_t) { return uint8_t(1); }));
  send({Scan::kShow, 1, 0x02, 0x01});
  TEST_ASSERT_FALSE(scan.takeAnswer(answer));
  TEST_ASSERT_TRUE(scan.draw(rgb));
  TEST_ASSERT_FALSE(scan.takeAnswer(answer));
  scan.shown(0x01020304);
  TEST_ASSERT_TRUE(scan.takeAnswer(answer));
  const uint8_t wanted[] = {0x82, 0, 0x02, 0x01, 0x04, 0x03, 0x02, 0x01};
  TEST_ASSERT_EQUAL_UINT8_ARRAY(wanted, answer, 8);
  TEST_ASSERT_FALSE(scan.takeAnswer(answer));  // once
  TEST_ASSERT_FALSE(scan.draw(rgb));           // the LEDs keep the picture, nothing to send again
}

void test_a_picture_that_was_never_loaded() {
  scan.begin(100, power, 0);
  scan.draw(rgb);
  TEST_ASSERT_TRUE(send({Scan::kShow, 9, 7, 0}));
  TEST_ASSERT_FALSE(scan.draw(rgb));
  TEST_ASSERT_TRUE(scan.takeAnswer(answer));
  TEST_ASSERT_EQUAL_UINT8(Scan::kNotLoaded, answer[1]);
  TEST_ASSERT_EQUAL_UINT8(7, answer[2]);
  scan.begin(100, power, 0);  // a new scan forgets the pictures of the one before
  send(load(3, 100, [](uint16_t) { return uint8_t(2); }));
  scan.begin(100, power, 0);
  send({Scan::kShow, 3, 1, 0});
  TEST_ASSERT_TRUE(scan.takeAnswer(answer));
  TEST_ASSERT_EQUAL_UINT8(Scan::kNotLoaded, answer[1]);
}

void test_messages_that_make_no_sense() {
  scan.begin(100, power, 0);
  TEST_ASSERT_FALSE(send({}));
  TEST_ASSERT_FALSE(send({0x05}));
  TEST_ASSERT_FALSE(send({Scan::kShow, 1}));
  TEST_ASSERT_FALSE(send({Scan::kPalette, 1, 2, 3}));
  auto message = load(1, 100, [](uint16_t) { return uint8_t(1); });
  message.push_back(0);
  TEST_ASSERT_FALSE(send(message));
  message.pop_back();
  message[1] = Scan::kPictures;
  TEST_ASSERT_FALSE(send(message));
  scan.end();
  message[1] = 1;
  TEST_ASSERT_FALSE_MESSAGE(send(message), "no scan, no pictures");
}

void test_the_supply_is_never_overloaded() {
  power.supplyMa = 3000.0f;
  for (const uint16_t leds : {1, 50, 200, 500, 600}) {
    scan.begin(leds, power, 0);
    send({Scan::kPalette, 0, 0, 0, 255, 0, 0, 0, 255, 0, 255, 255, 255});  // an app that asks for too much
    for (uint8_t color = 1; color < 4; ++color) {
      auto message = load(1, leds, [](uint16_t) { return uint8_t(0); });
      for (size_t i = 2; i < message.size(); ++i) message[i] = uint8_t(color * 0x55);
      send(message);
      send({Scan::kShow, 1, 1, 0});
      scan.draw(rgb);
      uint32_t sum = 0;
      for (size_t i = 0; i < size_t(leds) * 3; ++i) sum += rgb[i];
      const float ma = power.controllerMa + leds * power.ledIdleMa + float(sum) * power.ledFullMa / 765.0f;
      TEST_ASSERT_TRUE(ma <= 3000.0f);
    }
  }
  TEST_ASSERT_EQUAL_UINT8(255, safeLevel(50, power));
  power.supplyMa = 5000.0f;
  TEST_ASSERT_EQUAL_UINT8(121, safeLevel(500, power));  // the figures of the proposal
  TEST_ASSERT_EQUAL_UINT8(98, safeLevel(600, power));
  power.supplyMa = 100.0f;
  TEST_ASSERT_EQUAL_UINT8(1, safeLevel(600, power));  // a supply that is far too small
  power = PowerModel();
}

void test_the_scan_ends_with_the_phone() {
  scan.begin(100, power, 1000);
  TEST_ASSERT_TRUE(scan.tick(1000 + Scan::kSilenceMs));
  send({Scan::kShow, 0, 1, 0}, 50000);
  TEST_ASSERT_TRUE(scan.tick(49990));  // the message came in after the clock was read
  TEST_ASSERT_TRUE(scan.tick(50000 + Scan::kSilenceMs));
  TEST_ASSERT_FALSE(scan.tick(50001 + Scan::kSilenceMs));
  scan.begin(100, power, 0xFFFFFFF0u);  // the clock of the controller starts again after 50 days
  TEST_ASSERT_TRUE(scan.tick(5));
  send({Scan::kEnd});
  TEST_ASSERT_FALSE(scan.active());
}

}  // namespace

void setUp() {}
void tearDown() {}

int main() {
  UNITY_BEGIN();
  RUN_TEST(test_every_led_gets_its_colour);
  RUN_TEST(test_the_answer_waits_for_the_leds);
  RUN_TEST(test_a_picture_that_was_never_loaded);
  RUN_TEST(test_messages_that_make_no_sense);
  RUN_TEST(test_the_supply_is_never_overloaded);
  RUN_TEST(test_the_scan_ends_with_the_phone);
  return UNITY_END();
}
