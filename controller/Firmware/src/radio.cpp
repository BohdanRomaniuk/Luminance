#include "radio.h"

#include <WiFi.h>
#include <esp_mac.h>
#include <esp_wifi.h>

#include <algorithm>
#include <atomic>

#include "config.h"

namespace radio {

namespace {

using Own = tree::WifiOrders::Own;

// Set by the Wi-Fi library's own task. After join() everything counts from new, so a late
// report about the old connection cannot be taken for the new one: it has to be joined first.
std::atomic<bool> joined{false};
std::atomic<bool> addressGiven{false};
std::atomic<uint8_t> endReason{0};

Own ownNow = Own::Off;
bool searchRunning = false;
std::vector<Neighbour> found;

void onEvent(arduino_event_id_t event, arduino_event_info_t info) {
  switch (event) {
    case ARDUINO_EVENT_WIFI_STA_CONNECTED:
      joined = true;
      break;
    case ARDUINO_EVENT_WIFI_STA_GOT_IP:
      addressGiven = joined.load();
      break;
    case ARDUINO_EVENT_WIFI_STA_LOST_IP:
      addressGiven = false;
      break;
    case ARDUINO_EVENT_WIFI_STA_DISCONNECTED: {
      joined = false;
      addressGiven = false;
      const uint8_t reason = info.wifi_sta_disconnected.reason;
      if (reason != WIFI_REASON_ASSOC_LEAVE) endReason = reason;  // that one is our own wish
      break;
    }
    default:
      break;
  }
}

void disconnect() {
  WiFi.disconnect(false, false, 1000);
  delay(100);  // for the reports about it
  joined = false;
  addressGiven = false;
  endReason = 0;
}

}  // namespace

void begin(const String& host) {
  WiFi.onEvent(onEvent);
  WiFi.persistent(false);         // the details are kept by storage.cpp only
  WiFi.setHostname(host.c_str());  // must come before the first mode()
  WiFi.setAutoReconnect(false);   // when to try again is decided by the rules
  WiFi.setScanMethod(WIFI_ALL_CHANNEL_SCAN);  // of several routers with one name the strongest, not the first
  WiFi.mode(WIFI_STA);
  WiFi.setSleep(false);           // quicker answers; the controller has mains power
}

void join(const String& name, const String& password) {
  disconnect();
  WiFi.begin(name.c_str(), password.isEmpty() ? nullptr : password.c_str());
  WiFi.setSleep(false);
}

void retry() { esp_wifi_connect(); }

void leave() { disconnect(); }

void setOwn(Own own, const String& name, const String& password) {
  if (own == ownNow) return;
  if (own == Own::Off) {
    WiFi.softAPdisconnect(true);
    WiFi.mode(WIFI_STA);
  } else {
    // Look round first: once a phone is there, a search makes the network stutter.
    if (ownNow == Own::Off && !searchRunning && found.empty()) search();
    const IPAddress address(config::kOwnAddress);
    WiFi.mode(WIFI_AP_STA);
    WiFi.softAPConfig(address, address, IPAddress(255, 255, 255, 0));
    WiFi.softAP(name.c_str(), own == Own::Protected ? password.c_str() : nullptr);
    WiFi.AP.enableDhcpCaptivePortal();  // tells the phone's system about the page
  }
  WiFi.setSleep(false);
  ownNow = own;
}

Link link() {
  Link link;
  link.joined = joined;
  link.hasAddress = addressGiven;
  link.reason = endReason.exchange(0);
  link.phones = ownNow == Own::Off ? 0 : WiFi.softAPgetStationNum();
  return link;
}

IPAddress homeAddress() { return WiFi.localIP(); }
IPAddress ownAddress() { return IPAddress(config::kOwnAddress); }
int32_t signal() { return WiFi.RSSI(); }
int32_t channel() { return WiFi.channel(); }
String routerId() { return WiFi.BSSIDstr(); }

String hardwareId() {
  uint8_t mac[6] = {};
  esp_read_mac(mac, ESP_MAC_WIFI_STA);
  char text[13];
  snprintf(text, sizeof text, "%02x%02x%02x%02x%02x%02x", mac[0], mac[1], mac[2], mac[3], mac[4], mac[5]);
  return text;
}

void search() {
  if (searchRunning) return;
  // In the background, 120 ms on each channel.
  searchRunning = WiFi.scanNetworks(true, false, false, 120) != WIFI_SCAN_FAILED;
}

bool searching() { return searchRunning; }

const std::vector<Neighbour>& neighbours() { return found; }

void poll() {
  if (!searchRunning) return;
  const int16_t count = WiFi.scanComplete();
  if (count == WIFI_SCAN_RUNNING) return;
  searchRunning = false;
  if (count < 0) return;
  found.clear();
  for (int16_t i = 0; i < count; ++i) {
    const Neighbour one = {WiFi.SSID(i), WiFi.RSSI(i), WiFi.encryptionType(i) == WIFI_AUTH_OPEN};
    if (one.name.isEmpty()) continue;  // a hidden one
    // A network with several routers is listed once, with the strongest.
    const auto same = std::find_if(found.begin(), found.end(), [&](const Neighbour& n) { return n.name == one.name; });
    if (same == found.end()) {
      if (found.size() < 24) found.push_back(one);
    } else if (one.signal > same->signal) {
      *same = one;
    }
  }
  std::sort(found.begin(), found.end(), [](const Neighbour& a, const Neighbour& b) { return a.signal > b.signal; });
  WiFi.scanDelete();
}

}  // namespace radio
