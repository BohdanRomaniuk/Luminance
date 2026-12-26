#include "network.h"

#include <DNSServer.h>
#include <ESPmDNS.h>
#include <esp_sntp.h>
#include <sys/time.h>

#include <atomic>
#include <ctime>

#include "config.h"
#include "radio.h"
#include "shared.h"
#include "storage.h"
#include "wled_app.h"

namespace network {

namespace {

using Own = tree::WifiOrders::Own;
using Home = tree::WifiOrders::Home;

constexpr uint32_t kTaskStackBytes = 12288;
constexpr uint32_t kRestartDelayMs = 1200;
constexpr uint32_t kManageEveryMs = 25;
constexpr uint32_t kRetryMs = 500;          // while somebody waits for the result
constexpr uint32_t kQuietRetryMs = 3000;    // while the home network is away

tree::WifiRules rules;
Own own = Own::Off;
String deviceId, hostName, ownName, ownPassword, givenName;
String homeName, homePassword;  // stored
String newName, newPassword;    // being tried

DNSServer dns;
bool wasConnected = false;
bool retryPending = false;
uint32_t retryAtMs = 0;

bool restartPending = false;
uint32_t restartAtMs = 0;

bool buttonDown = false;
uint32_t buttonSinceMs = 0;
bool buttonUsed = false;
bool resetReady = false;  // held so long that letting go erases everything

std::atomic<bool> internetTime{false};

uint32_t filmOrderDone = 0xFF;
bool filmStale = false;
uint32_t filmWaitingSinceMs = 0;

void askForTheTime() {
  sntp_set_time_sync_notification_cb([](struct timeval*) { internetTime = true; });
  configTzTime(storage::timeZone().c_str(), config::kNtpServer1, config::kNtpServer2, config::kNtpServer3);
}

// Tells the Wi-Fi which services are here. The app and the WLED app find the controller by it.
void announce() {
  if (!MDNS.begin(hostName)) return;
  MDNS.setInstanceName(givenName);
  MDNS.addService("http", "tcp", 80);
  MDNS.addService("luminance", "tcp", 80);
  MDNS.addServiceTxt("luminance", "tcp", "id", deviceId.c_str());
  wledapp::announce(deviceId);
}

// True once when the button has been held for three seconds. Held for twelve, everything is
// erased as soon as it is let go.
bool buttonHeld(uint32_t nowMs) {
  if (config::kPinButton < 0) return false;
  if (digitalRead(config::kPinButton) != LOW) {
    if (resetReady) {
      Serial.println("Button: everything is forgotten");
      forgetEverything();
    }
    buttonDown = resetReady = false;
    return false;
  }
  if (!buttonDown) {
    buttonDown = true;
    buttonUsed = false;
    buttonSinceMs = nowMs;
  }
  const uint32_t heldMs = nowMs - buttonSinceMs;
  resetReady = heldMs >= config::kButtonResetMs;
  if (buttonUsed || heldMs < config::kButtonOpenMs) return false;
  buttonUsed = true;
  return true;
}

void setOwn(Own wanted) {
  if (wanted == own) return;
  radio::setOwn(wanted, ownName, ownPassword);
  if (wanted == Own::Off) {
    dns.stop();
    Serial.println("Own network closed");
  } else {
    // Every name asked for leads here; that is what makes a phone offer the page by itself.
    dns.setErrorReplyCode(DNSReplyCode::NoError);
    dns.start(53, "*", radio::ownAddress());
    Serial.printf("Own network \"%s\" %s, page at http://%s\n", ownName.c_str(),
                  wanted == Own::Open ? "open" : "open with the password shown on the page",
                  radio::ownAddress().toString().c_str());
  }
  own = wanted;
}

void manageWifi() {
  const uint32_t nowMs = millis();
  const radio::Link link = radio::link();

  tree::WifiInput input;
  input.nowMs = nowMs;
  input.stored = !homeName.isEmpty();
  input.alone = shared.settings().get(tree::Setting::Alone) != 0;
  input.joined = link.joined;
  input.hasAddress = link.hasAddress;
  input.reason = link.reason;
  input.phones = link.phones;
  input.button = buttonHeld(nowMs);
  const tree::WifiOrders orders = rules.update(input);

  if (orders.storeNew) {
    homeName = newName;
    homePassword = newPassword;
    newPassword = "";
    storage::setHome(homeName, homePassword);
    if (input.alone) shared.change([](Choices& c) { c.settings.set(tree::Setting::Alone, 0); });
  }

  if (orders.home != Home::Nothing) retryPending = false;
  switch (orders.home) {
    case Home::JoinNew:    radio::join(newName, newPassword); break;
    case Home::JoinStored: radio::join(homeName, homePassword); break;
    case Home::Leave:      radio::leave(); break;
    case Home::Nothing:
      // The radio tries only once by itself. While a phone is in the own network it is left
      // alone, except for the attempt this phone is waiting for.
      if (link.reason != 0 && rules.link() == tree::JoinState::Connecting) {
        const bool waitedFor = rules.attempt() == tree::JoinState::Connecting;
        if (waitedFor || own == Own::Off) {
          retryPending = true;
          retryAtMs = nowMs + (waitedFor ? kRetryMs : kQuietRetryMs);
        }
      }
      break;
  }
  if (retryPending && int32_t(nowMs - retryAtMs) >= 0) {
    retryPending = false;
    if (rules.link() == tree::JoinState::Connecting) radio::retry();
  }

  setOwn(orders.own);

  const bool connected = link.hasAddress && orders.home == Home::Nothing;
  if (connected && !wasConnected) {
    Serial.printf("Wi-Fi connected, page at http://%s or http://%s.local\n",
                  radio::homeAddress().toString().c_str(), hostName.c_str());
    askForTheTime();  // asking anew gets the time within seconds
  } else if (!connected && wasConnected) {
    Serial.println("Wi-Fi connection lost");
  }
  wasConnected = connected;
}

// Gives the lights task the picture it has asked for.
void serveFilm() {
  const uint32_t order = shared.filmOrder();
  if (order == filmOrderDone && !filmStale) return;
  FilmFile film;
  film.slot = Shared::slotOf(order);
  const size_t size = film.slot >= 0 ? storage::filmEntry(uint8_t(film.slot)).bytes : 0;
  if (size > 0) {
    if (roomInMemory(size)) {
      film.file = storage::film(uint8_t(film.slot));
    } else if (filmWaitingSinceMs == 0) {
      shared.giveFilm(FilmFile());  // the one that is shown now has to go first
      filmWaitingSinceMs = millis() | 1u;
      return;
    } else if (millis() - filmWaitingSinceMs < 500) {
      return;
    } else {
      Serial.println("Not enough memory for the picture");
      film.slot = -1;
    }
  }
  if (film.slot >= 0) shared.giveFilm(std::move(film));
  filmOrderDone = order;
  filmStale = false;
  filmWaitingSinceMs = 0;
}

// Board LED: on while letting go of the button would erase everything, fast blinking while
// the own network is there, slow blinking while the home network cannot be reached, off when
// all is well.
void showState() {
  if (config::kPinStatusLed < 0) return;
  const uint32_t nowMs = millis();
  const bool cutOff = rules.link() == tree::JoinState::Connecting;
  const bool on = resetReady ? true : own != Own::Off ? (nowMs / 150) % 2 == 0 : cutOff && (nowMs / 1000) % 2 == 0;
  digitalWrite(config::kPinStatusLed, on ? HIGH : LOW);
}

void task(void*) {
  if (config::kPinStatusLed >= 0) pinMode(config::kPinStatusLed, OUTPUT);
  if (config::kPinButton >= 0) pinMode(config::kPinButton, INPUT_PULLUP);

  radio::begin(hostName);
  ownPassword = storage::ownPassword();
  announce();
  web::begin();

  uint32_t lastManageMs = 0;
  for (;;) {
    radio::poll();
    if (millis() - lastManageMs >= kManageEveryMs) {
      lastManageMs = millis();
      manageWifi();
    }
    web::poll();
    wledapp::poll();
    serveFilm();
    // Not during a scan: writing to flash memory would hold up the pictures.
    if (!scan.active() && shared.dueForSaving(config::kSaveAfterMs)) storage::save(shared.choices());
    showState();
    if (restartPending && int32_t(millis() - restartAtMs) >= 0) {
      if (shared.dueForSaving(0)) storage::save(shared.choices());
      Serial.println("Restarting");
      Serial.flush();
      ESP.restart();
    }
    delay(2);
  }
}

}  // namespace

void start() {
  deviceId = radio::hardwareId();
  const String part = deviceId.substring(8);
  hostName = String(config::kHost) + part;
  String upper = part;
  upper.toUpperCase();
  ownName = String(config::kOwnNetwork) + upper;
  givenName = storage::name();
  homeName = storage::homeName();
  homePassword = storage::homePassword();
  // Core 0 is where the Wi-Fi driver runs; the lights task has core 1 to itself.
  xTaskCreatePinnedToCore(task, "network", kTaskStackBytes, nullptr, 1, nullptr, 0);
}

WifiState wifi() {
  WifiState state;
  state.link = rules.link();
  state.attempt = rules.attempt();
  state.own = own;
  state.homeName = homeName;
  state.ownName = ownName;
  state.ownPassword = ownPassword;
  return state;
}

const String& id() { return deviceId; }
const String& host() { return hostName; }
const String& name() { return givenName; }

void setName(const String& name) {
  if (name == givenName) return;
  givenName = name;
  storage::setName(name);
  MDNS.end();
  announce();
}

void joinHome(const String& name, const String& password) {
  newName = name;
  newPassword = password;
  rules.tryNew(millis());
}

void forgetHome() {
  storage::forgetHome();
  homeName = homePassword = "";
  rules.forget();
}

void forgetEverything() {
  shared.dueForSaving(0);  // nothing of the old state may be written back
  storage::eraseAll();
  restartSoon();
}

void filmChanged() {
  filmStale = true;
  shared.picturesChanged();  // so that the page and the app look again
}

void setTimeZone(const String& rule) {
  if (rule == storage::timeZone()) return;
  storage::setTimeZone(rule);
  setenv("TZ", rule.c_str(), 1);
  tzset();
}

void setTime(int64_t utc) {
  if (internetTime) return;
  const timeval now = {time_t(utc), 0};
  settimeofday(&now, nullptr);
}

void restartSoon() {
  restartAtMs = millis() + kRestartDelayMs;
  restartPending = true;
}

}  // namespace network
