#pragma once

#include <cstdint>

namespace tree {

// The rules of the Wi-Fi connection: when the controller opens its own network, what it does
// with a name and password somebody typed in, and what it tells about the result. The network
// task (src/network.cpp) asks these rules several times a second and passes the orders on to
// the radio (src/radio.cpp).
//
//  - While no home network is stored the own network is open to everyone and stays open.
//  - A new name and password are tried while the own network keeps running, so the phone hears
//    at once if the password was wrong. Only details that worked are stored.
//  - If the home network is gone for some minutes the own network opens as well, this time
//    with the password of the device, and closes again when the home network is back. After a
//    power cut a router needs longer to start than the controller, hence the minutes.
//  - Holding the button opens the own network without a password for ten minutes: whoever can
//    reach the button may set the controller up.
//  - Used alone, without a home network, the own network is always on, with the password.
enum class JoinState : uint8_t {
  Idle,           // nobody has tried anything
  Connecting,
  Connected,
  WrongPassword,
  NotFound,       // no such network: wrong name, too far away, or 5 GHz only
  NoAddress,      // joined, but the router gave no address
  Failed,         // refused for another reason
};
const char* joinStateName(JoinState state);

struct WifiInput {
  uint32_t nowMs = 0;
  bool stored = false;     // the details of a home network are stored
  bool alone = false;      // the user wants no home network
  bool joined = false;     // connected to the router ...
  bool hasAddress = false; // ... and given an address
  uint8_t reason = 0;      // why the connection ended since the last call (a number of the
                           // Wi-Fi driver), 0 if it did not
  uint8_t phones = 0;      // devices in the own network
  bool button = false;     // held down for three seconds since the last call
};

struct WifiOrders {
  enum class Own : uint8_t { Off, Open, Protected };
  enum class Home : uint8_t { Nothing, JoinStored, JoinNew, Leave };
  Own own = Own::Off;          // how the own network should be now
  Home home = Home::Nothing;   // something to do now, once
  bool storeNew = false;       // the new details have worked: keep them, once
};

class WifiRules {
 public:
  // Somebody typed in new details; the caller keeps them and hands them to the radio when told
  // JoinNew.
  void tryNew(uint32_t nowMs);
  // The stored details were deleted.
  void forget();

  WifiOrders update(const WifiInput& input);

  // The connection as it is: Idle, Connecting or Connected.
  JoinState link() const { return link_; }
  // What became of the last attempt with new details; Idle if there was none.
  JoinState attempt() const { return attempt_; }

 private:
  enum class Phase : uint8_t { Start, Alone, NoHome, Trying, Home };

  WifiOrders::Own ownNetwork(const WifiInput& input);
  void judge(const WifiInput& input);

  Phase phase_ = Phase::Start;
  JoinState link_ = JoinState::Idle;
  JoinState attempt_ = JoinState::Idle;
  bool tryRequested_ = false;
  uint32_t tryStartMs_ = 0;
  uint8_t refusals_ = 0, misses_ = 0;
  bool wasJoined_ = false;
  bool cutOff_ = false;          // no connection to the stored network ...
  uint32_t cutOffSinceMs_ = 0;   // ... since then
  uint32_t lastJoinMs_ = 0;
  uint32_t connectedAtMs_ = 0;
  uint32_t lastPhoneMs_ = 0;
  bool buttonOpen_ = false;
  uint32_t buttonMs_ = 0;
  WifiOrders::Own own_ = WifiOrders::Own::Off;
};

constexpr uint32_t kTryMs = 25000;            // for new details, then the attempt has failed
constexpr uint32_t kHomeGoneMs = 4 * 60000;   // the own network opens after so long without the home network
constexpr uint32_t kRejoinMs = 30000;         // between two attempts to come back to it
constexpr uint32_t kCloseAfterMs = 120000;    // the own network closes so long after the home network is reached ...
constexpr uint32_t kCloseEmptyMs = 20000;     // ... or already now, if no phone is in it
constexpr uint32_t kButtonOpenMs = 600000;    // open after the button was held, and longer while a phone is there

}  // namespace tree
