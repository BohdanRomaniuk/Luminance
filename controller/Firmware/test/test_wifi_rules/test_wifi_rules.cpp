// The rules of the Wi-Fi set-up, played through with an imagined radio.

#include <unity.h>

#include "tree/wifi_rules.h"

using namespace tree;
using Own = WifiOrders::Own;
using Home = WifiOrders::Home;

namespace {

constexpr uint32_t kStepMs = 100;

// The controller in its surroundings: a router that may be off, and what is typed in.
struct World {
  WifiRules rules;
  WifiInput input;
  Own own = Own::Off;
  Home lastOrder = Home::Nothing;
  int joins = 0;
  bool routerOn = true;
  bool passwordRight = true, nameRight = true, givesAddress = true;
  Home joining = Home::Nothing;
  uint32_t joiningSince = 0;
  bool newStored = false;

  void step() {
    input.nowMs += kStepMs;
    input.reason = 0;
    if (joining != Home::Nothing && !input.joined) {
      const uint32_t took = input.nowMs - joiningSince;
      const bool right = joining == Home::JoinStored || (passwordRight && nameRight);
      if (!routerOn || (joining == Home::JoinNew && !nameRight)) {
        if (took % 3000 < kStepMs) input.reason = 201;
      } else if (!right) {
        if (took % 2500 < kStepMs) input.reason = took < 3000 ? 15 : 204;
      } else if (took >= 2000) {
        input.joined = true;
      }
    } else if (input.joined && !routerOn) {
      input.joined = input.hasAddress = false;
      input.reason = 200;
    } else if (input.joined && !input.hasAddress && givesAddress) {
      input.hasAddress = true;
    }
    const WifiOrders orders = rules.update(input);
    input.button = false;
    own = orders.own;
    if (orders.storeNew) {
      newStored = input.stored = true;
      input.alone = false;
    }
    if (orders.home != Home::Nothing) {
      lastOrder = orders.home;
      input.joined = input.hasAddress = false;
      joining = orders.home == Home::Leave ? Home::Nothing : orders.home;
      joiningSince = input.nowMs;
      if (joining != Home::Nothing) ++joins;
    }
  }
  void run(uint32_t ms) {
    for (uint32_t passed = 0; passed < ms; passed += kStepMs) step();
  }
};

void test_first_start_stays_open() {
  World world;
  world.step();
  TEST_ASSERT_TRUE(world.own == Own::Open);
  world.run(3600000);
  TEST_ASSERT_TRUE(world.own == Own::Open);
  TEST_ASSERT_EQUAL_INT(0, world.joins);
  TEST_ASSERT_TRUE(world.rules.link() == JoinState::Idle);
}

void test_right_password() {
  World world;
  world.run(1000);
  world.input.phones = 1;
  world.rules.tryNew(world.input.nowMs);
  world.step();
  TEST_ASSERT_TRUE(world.lastOrder == Home::JoinNew);
  TEST_ASSERT_TRUE(world.rules.attempt() == JoinState::Connecting);
  TEST_ASSERT_TRUE_MESSAGE(world.own == Own::Open, "the phone must be able to wait for the result");
  world.run(5000);
  TEST_ASSERT_TRUE(world.newStored);
  TEST_ASSERT_TRUE(world.rules.attempt() == JoinState::Connected);
  TEST_ASSERT_TRUE(world.rules.link() == JoinState::Connected);
  TEST_ASSERT_TRUE(world.own == Own::Open);  // the phone reads the new address
  world.run(kCloseAfterMs);
  TEST_ASSERT_TRUE(world.own == Own::Off);
}

void test_the_own_network_closes_early_when_the_phone_has_left() {
  World world;
  world.run(1000);
  world.input.phones = 1;
  world.rules.tryNew(world.input.nowMs);
  world.run(5000);
  world.input.phones = 0;
  world.run(20000);
  TEST_ASSERT_TRUE(world.own == Own::Off);
}

void test_wrong_password_is_told_quickly_and_not_stored() {
  World world;
  world.passwordRight = false;
  world.run(1000);
  world.rules.tryNew(world.input.nowMs);
  world.run(6000);
  TEST_ASSERT_TRUE(world.rules.attempt() == JoinState::WrongPassword);
  TEST_ASSERT_FALSE(world.newStored);
  TEST_ASSERT_TRUE(world.own == Own::Open);
  TEST_ASSERT_TRUE(world.lastOrder == Home::Leave);

  world.passwordRight = true;  // second try
  world.rules.tryNew(world.input.nowMs);
  world.run(5000);
  TEST_ASSERT_TRUE(world.rules.attempt() == JoinState::Connected);
  TEST_ASSERT_TRUE(world.newStored);
}

void test_unknown_network_and_missing_address() {
  World world;
  world.nameRight = false;
  world.run(1000);
  world.rules.tryNew(world.input.nowMs);
  world.run(12000);
  TEST_ASSERT_TRUE(world.rules.attempt() == JoinState::NotFound);
  world.nameRight = true;
  world.givesAddress = false;
  world.rules.tryNew(world.input.nowMs);
  world.run(kTryMs + 1000);
  TEST_ASSERT_TRUE(world.rules.attempt() == JoinState::NoAddress);
  TEST_ASSERT_FALSE(world.newStored);
}

void test_a_failed_change_returns_to_the_old_network() {
  World world;
  world.input.stored = true;
  world.run(5000);
  TEST_ASSERT_TRUE(world.rules.link() == JoinState::Connected);
  TEST_ASSERT_TRUE(world.own == Own::Off);
  world.passwordRight = false;
  world.rules.tryNew(world.input.nowMs);
  world.step();
  TEST_ASSERT_TRUE(world.rules.link() == JoinState::Connecting);
  world.run(15000);
  TEST_ASSERT_TRUE(world.rules.attempt() == JoinState::WrongPassword);
  TEST_ASSERT_TRUE(world.rules.link() == JoinState::Connected);
  TEST_ASSERT_TRUE(world.lastOrder == Home::JoinStored);
  TEST_ASSERT_FALSE(world.newStored);
}

void test_the_router_goes_away_and_comes_back() {
  World world;
  world.input.stored = true;
  world.run(60000);
  world.routerOn = false;
  world.run(kHomeGoneMs - 10000);
  TEST_ASSERT_TRUE_MESSAGE(world.own == Own::Off, "a router that restarts opens nothing");
  world.run(20000);
  TEST_ASSERT_TRUE_MESSAGE(world.own == Own::Protected, "opened by itself: with the password");
  const int joins = world.joins;
  world.run(5 * kRejoinMs);
  TEST_ASSERT_INT_WITHIN(1, 5, world.joins - joins);
  world.input.phones = 1;
  const int before = world.joins;
  world.run(5 * kRejoinMs);
  TEST_ASSERT_EQUAL_INT_MESSAGE(before, world.joins, "no search while a phone is in the own network");
  world.input.phones = 0;
  world.routerOn = true;
  world.run(kRejoinMs + 30000);
  TEST_ASSERT_TRUE(world.rules.link() == JoinState::Connected);
  TEST_ASSERT_TRUE(world.own == Own::Off);
}

void test_the_button_opens_without_a_password() {
  World world;
  world.input.stored = true;
  world.run(60000);
  world.input.button = true;
  world.step();
  TEST_ASSERT_TRUE(world.own == Own::Open);
  world.run(kButtonOpenMs / 2);
  TEST_ASSERT_TRUE(world.own == Own::Open);
  world.input.phones = 1;
  world.run(kButtonOpenMs);
  TEST_ASSERT_TRUE_MESSAGE(world.own == Own::Open, "not closed while somebody uses it");
  world.input.phones = 0;
  world.run(90000);
  TEST_ASSERT_TRUE(world.own == Own::Off);
  TEST_ASSERT_TRUE(world.rules.link() == JoinState::Connected);
}

// Whoever has opened the network with the button and then chooses to do without a home
// network gets the protected one at once, not ten minutes later.
void test_alone_after_the_button() {
  World world;
  world.run(1000);
  world.input.button = true;
  world.run(25);
  world.input.button = false;
  world.run(1000);
  TEST_ASSERT_TRUE(world.own == Own::Open);
  world.input.alone = true;
  world.run(100);
  TEST_ASSERT_TRUE(world.own == Own::Protected);
  // The button still opens it again: the password may have been forgotten.
  world.input.button = true;
  world.run(25);
  world.input.button = false;
  world.run(1000);
  TEST_ASSERT_TRUE(world.own == Own::Open);
}

void test_used_alone() {
  World world;
  world.run(1000);
  world.input.alone = true;
  world.run(1000);
  TEST_ASSERT_TRUE(world.own == Own::Protected);
  world.run(3600000);
  TEST_ASSERT_TRUE(world.own == Own::Protected);
  TEST_ASSERT_EQUAL_INT(0, world.joins);
  // Later there is a home network after all.
  world.rules.tryNew(world.input.nowMs);
  world.run(5000);
  TEST_ASSERT_TRUE(world.newStored);
  TEST_ASSERT_TRUE(world.rules.link() == JoinState::Connected);
}

void test_forgetting_the_home_network() {
  World world;
  world.input.stored = true;
  world.run(60000);
  world.input.stored = false;
  world.rules.forget();
  world.step();
  TEST_ASSERT_TRUE(world.lastOrder == Home::Leave);
  TEST_ASSERT_TRUE(world.own == Own::Open);
}

void test_names_for_the_page() {
  TEST_ASSERT_EQUAL_STRING("wrong_password", joinStateName(JoinState::WrongPassword));
  TEST_ASSERT_EQUAL_STRING("connected", joinStateName(JoinState::Connected));
}

}  // namespace

void setUp() {}
void tearDown() {}

int main() {
  UNITY_BEGIN();
  RUN_TEST(test_first_start_stays_open);
  RUN_TEST(test_right_password);
  RUN_TEST(test_the_own_network_closes_early_when_the_phone_has_left);
  RUN_TEST(test_wrong_password_is_told_quickly_and_not_stored);
  RUN_TEST(test_unknown_network_and_missing_address);
  RUN_TEST(test_a_failed_change_returns_to_the_old_network);
  RUN_TEST(test_the_router_goes_away_and_comes_back);
  RUN_TEST(test_the_button_opens_without_a_password);
  RUN_TEST(test_used_alone);
  RUN_TEST(test_alone_after_the_button);
  RUN_TEST(test_forgetting_the_home_network);
  RUN_TEST(test_names_for_the_page);
  return UNITY_END();
}
