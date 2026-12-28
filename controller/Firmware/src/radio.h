#pragma once

#include <Arduino.h>

#include <vector>

#include "tree/wifi_rules.h"

// The Wi-Fi hardware. It does what the rules in tree/wifi_rules.h decide (network.cpp asks
// them) and reports what has happened. Used by the network task only.
namespace radio {

void begin(const String& host);

// Join a network, leaving any other. The outcome shows in link().
void join(const String& name, const String& password);
void retry();  // once more with the same details
void leave();

// The controller's own network. "Open" and "Protected" differ in the password.
void setOwn(tree::WifiOrders::Own own, const String& name, const String& password);

struct Link {
  bool joined = false;      // connected to the router ...
  bool hasAddress = false;  // ... and given an address
  uint8_t reason = 0;       // why the connection ended or failed since the last call, 0 if it did not
  uint8_t phones = 0;       // devices in the own network
};
Link link();

IPAddress homeAddress();
IPAddress ownAddress();
int32_t signal();     // dBm
int32_t channel();
String routerId();    // the router's hardware address
String hardwareId();  // the controller's, 12 hexadecimal digits

// Networks in reach. A search takes about two seconds, in which the own network stutters.
struct Neighbour {
  String name;
  int32_t signal;
  bool open;
};
void search();
bool searching();
const std::vector<Neighbour>& neighbours();  // of the last search, the strongest first

void poll();

}  // namespace radio
