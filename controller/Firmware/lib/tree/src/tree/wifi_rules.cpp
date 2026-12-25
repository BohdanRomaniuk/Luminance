#include "tree/wifi_rules.h"

namespace tree {

namespace {

// Numbers of the ESP32's Wi-Fi driver (wifi_err_reason_t).
bool isRefusal(uint8_t reason) {
  // 15: the handshake with the password timed out, 202: refused, 204: handshake failed.
  return reason == 15 || reason == 202 || reason == 204;
}
bool isMissing(uint8_t reason) { return reason == 201; }

}  // namespace

const char* joinStateName(JoinState state) {
  switch (state) {
    case JoinState::Idle:          return "idle";
    case JoinState::Connecting:    return "connecting";
    case JoinState::Connected:     return "connected";
    case JoinState::WrongPassword: return "wrong_password";
    case JoinState::NotFound:      return "not_found";
    case JoinState::NoAddress:     return "no_address";
    case JoinState::Failed:        return "failed";
  }
  return "";
}

void WifiRules::tryNew(uint32_t nowMs) {
  tryRequested_ = true;
  tryStartMs_ = nowMs;
  attempt_ = JoinState::Connecting;
  refusals_ = misses_ = 0;
  wasJoined_ = false;
}

void WifiRules::forget() {
  phase_ = Phase::Start;
  attempt_ = JoinState::Idle;
  tryRequested_ = false;
}

// What has become of the attempt? One refusal may be bad luck on the radio, two are a wrong
// password.
void WifiRules::judge(const WifiInput& input) {
  if (isRefusal(input.reason)) ++refusals_;
  if (isMissing(input.reason)) ++misses_;
  if (input.joined) wasJoined_ = true;
  if (input.hasAddress) {
    attempt_ = JoinState::Connected;
  } else if (refusals_ >= 2) {
    attempt_ = JoinState::WrongPassword;
  } else if (misses_ >= 3) {
    attempt_ = JoinState::NotFound;
  } else if (input.nowMs - tryStartMs_ >= kTryMs) {
    attempt_ = wasJoined_      ? JoinState::NoAddress
               : refusals_ > 0 ? JoinState::WrongPassword
               : misses_ > 0   ? JoinState::NotFound
                               : JoinState::Failed;
  }
}

WifiOrders WifiRules::update(const WifiInput& input) {
  using Home = WifiOrders::Home;
  WifiOrders orders;

  if (tryRequested_) {
    tryRequested_ = false;
    phase_ = Phase::Trying;
    orders.home = Home::JoinNew;
  } else if (phase_ == Phase::Trying) {
    judge(input);
    if (attempt_ == JoinState::Connected) {
      orders.storeNew = true;
      phase_ = Phase::Home;
      cutOff_ = false;
      connectedAtMs_ = input.nowMs;
    } else if (attempt_ != JoinState::Connecting) {
      // Back to what was there before.
      phase_ = input.stored && !input.alone ? Phase::Home : (input.alone ? Phase::Alone : Phase::NoHome);
      orders.home = phase_ == Phase::Home ? Home::JoinStored : Home::Leave;
      cutOff_ = true;
      cutOffSinceMs_ = lastJoinMs_ = input.nowMs;
    }
  } else {
    const Phase wanted = input.alone ? Phase::Alone : (input.stored ? Phase::Home : Phase::NoHome);
    if (wanted != phase_) {
      phase_ = wanted;
      orders.home = wanted == Phase::Home ? Home::JoinStored : Home::Leave;
      if (wanted == Phase::Alone) buttonOpen_ = false;  // chosen just now: protected from the start
      cutOff_ = wanted == Phase::Home;
      cutOffSinceMs_ = lastJoinMs_ = input.nowMs;
    } else if (phase_ == Phase::Home) {
      if (input.hasAddress) {
        if (cutOff_) connectedAtMs_ = input.nowMs;
        cutOff_ = false;
      } else {
        if (!cutOff_) cutOffSinceMs_ = lastJoinMs_ = input.nowMs;
        cutOff_ = true;
        // Looking for the home network makes the own one stutter, so not while a phone is there.
        if (input.nowMs - lastJoinMs_ >= kRejoinMs && input.phones == 0) {
          orders.home = Home::JoinStored;
          lastJoinMs_ = input.nowMs;
        }
      }
    }
  }

  const bool homeWanted = phase_ == Phase::Home || phase_ == Phase::Trying;
  const bool connected = input.hasAddress && orders.home == Home::Nothing;  // an order ends the old connection
  link_ = !homeWanted ? JoinState::Idle : (connected ? JoinState::Connected : JoinState::Connecting);

  orders.own = own_ = ownNetwork(input);
  return orders;
}

WifiOrders::Own WifiRules::ownNetwork(const WifiInput& input) {
  using Own = WifiOrders::Own;
  if (input.phones > 0) lastPhoneMs_ = input.nowMs;
  if (input.button) {
    buttonOpen_ = true;
    buttonMs_ = input.nowMs;
  }
  if (buttonOpen_ && input.nowMs - buttonMs_ >= kButtonOpenMs &&
      (input.phones == 0 && input.nowMs - lastPhoneMs_ >= 60000)) {
    buttonOpen_ = false;
  }

  if (phase_ == Phase::Trying) return own_;  // as it was: the phone waits for the result
  if (buttonOpen_) return Own::Open;
  if (phase_ == Phase::Alone) return Own::Protected;
  if (phase_ == Phase::NoHome) return Own::Open;

  if (!cutOff_) {
    // Connected. The own network stays a little for the phone that is reading the result.
    if (own_ == Own::Off) return Own::Off;
    const bool waited = input.nowMs - connectedAtMs_ >= kCloseAfterMs;
    const bool left = input.phones == 0 && input.nowMs - connectedAtMs_ >= kCloseEmptyMs;
    return waited || left ? Own::Off : own_;
  }
  if (own_ != Own::Off) return own_;
  return input.nowMs - cutOffSinceMs_ >= kHomeGoneMs ? Own::Protected : Own::Off;
}

}  // namespace tree
