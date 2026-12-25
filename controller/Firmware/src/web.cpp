#include <Arduino.h>

#include <Update.h>
#include <WebServer.h>

#include <cstring>
#include <ctime>
#include <new>

#include "boot_guard.h"
#include "config.h"
#include "json_writer.h"
#include "network.h"
#include "radio.h"
#include "shared.h"
#include "storage.h"
#include "tree/effects.h"
#include "tree/palettes.h"
#include "tree/pins.h"
#include "tree/request_guard.h"
#include "web_page.h"
#include "wled_app.h"

// The API behind the page and the app. docs/protocol.md describes it in full.
//
//   GET  /                the page
//   GET  /api/status      what the tree is doing right now
//   GET  /api/settings    all settings with their allowed ranges
//   POST /api/settings    change settings: key=value pairs, keys as in tree/settings.h, and
//                         name=, timeZone=
//   GET  /api/effects     all effects with their parameters, and the palettes
//   POST /api/effect      effect=KEY and any of its parameters, text=, reset=1: show it like this
//   POST /api/show        what=band|led|identify|order|none, led=NUMBER, seconds=
//   POST /api/scan        on=1|0: scan mode; the pictures come over /ws, see tree/scan.h
//   GET  /api/layout      the file with the LED positions, see tree/led_map.h
//   POST /api/layout      a new one, as a file upload
//   GET  /api/films       which of the places for the user's own pictures are taken
//   GET  /api/film        slot=NUMBER: a picture as a file, see tree/film.h
//   POST /api/film        slot=NUMBER in the address: store one, as a file upload
//   DELETE /api/film      slot=NUMBER in the address
//   POST /api/drawing     seconds= in the address: only show a picture for a while, as a file upload
//   GET  /api/live        the colours the LEDs show, 3 bytes for each
//   GET  /api/networks    Wi-Fi networks in reach; search=1 looks for them again
//   GET  /api/wifi        the connection, and the controller's own network
//   POST /api/wifi        name=, password=: try this home network
//   POST /api/time        utc=SECONDS, for houses without internet
//   POST /api/reset       what=wifi|layout|effects|all
//   POST /api/restart
//   POST /update          new firmware as a file upload
//
// The routes for the WLED phone app (/json..., /ws) are in wled_app.cpp.
//
// Two rules keep a web page from somewhere else on the internet, opened on a phone in the
// same Wi-Fi, from reconfiguring or reflashing the controller behind the user's back:
//
//   - Everything that changes something must carry the header "X-Requested-With: luminance".
//     A foreign page cannot add that header to a request it sends here.
//   - Every request must be addressed to the controller by its number or its own name,
//     see addressedToController().

namespace web {

namespace {

constexpr char kRequiredHeader[] = "X-Requested-With";
constexpr char kRequiredValue[] = "luminance";
constexpr char kJson[] = "application/json";
constexpr char kText[] = "text/plain";
constexpr char kBytes[] = "application/octet-stream";

constexpr int32_t kApiVersion = 1;
constexpr time_t kEarliestValidTime = 1700000000;  // before this the clock has not been set

// The library's server deals with one connection at a time and waits five seconds for one that
// says nothing. Browsers like to open such connections in advance, and on a weak Wi-Fi a request
// can be late, so everybody else would have to wait. Here a silent one steps aside until it speaks.
class Server : public WebServer {
 public:
  Server() : WebServer(kPort) { _server = NetworkServer(kPort, kQueue); }
  void poll() {
    if (_currentStatus == HC_WAIT_READ && !_currentClient.available()) stepAside();
    if (_currentStatus == HC_NONE) callIn();
    handleClient();
  }

 private:
  struct Silent {
    NetworkClient client;
    uint32_t since = 0;
  };
  static constexpr uint16_t kPort = 80;
  // A browser opens up to six connections at once. The library lets only four wait at the door,
  // and the others would try again after a second. More than six the network library cannot hold.
  static constexpr uint8_t kQueue = 6;
  static constexpr uint32_t kLongestSilenceMs = 5000;
  Silent aside_[4];

  // The present one makes room. If no place is free, the one that has waited longest has to go.
  void stepAside() {
    Silent* place = aside_;
    for (Silent& s : aside_) {
      if (!s.client.connected()) {
        place = &s;
        break;
      }
      if (int32_t(s.since - place->since) < 0) place = &s;
    }
    place->client.stop();
    place->client = _currentClient;
    place->since = _statusChange;
    closeClient();
    _currentStatus = HC_NONE;
  }

  // Whoever has begun to speak meanwhile is next.
  void callIn() {
    for (Silent& s : aside_) {
      if (s.client.available()) {
        _currentClient = s.client;
        _currentStatus = HC_WAIT_READ;
        _statusChange = millis();
        s.client = NetworkClient();
        return;
      }
      if (!s.client.connected() || millis() - s.since > kLongestSilenceMs) s.client.stop();
    }
  }
};

Server server;

enum class Upload : uint8_t { None, Refused, Running, Received, Failed };
Upload firmwareState = Upload::None;

struct Problem {
  int code = 0;  // of the answer; 0: all is well
  const char* text = "";
};

// A file that is arriving.
struct Arriving {
  Upload state = Upload::None;
  Problem problem;
  FileData file;  // unless it goes straight to the flash memory
  size_t room = 0;
};
Arriving layoutUpload, filmUpload, drawingUpload;
storage::FilmWriter filmWriter;

void sendJson(const Json& json) { server.send(200, kJson, json.text()); }
void sendOk() { server.send(200, kJson, "{\"ok\":true}"); }
void sendError(int code, const char* message) { server.send(code, kText, message); }

// True if the request was sent to the controller's own address or name, and not to a
// foreign site whose name has been pointed here (see tree/request_guard.h).
bool addressedToController() { return tree::hostIsOwn(server.hostHeader().c_str(), network::host().c_str()); }

// Whether the request came from a phone in the controller's own network.
bool fromOwnNetwork() {
  if (network::wifi().own == tree::WifiOrders::Own::Off) return false;
  const IPAddress sender = server.client().remoteIP(), own = radio::ownAddress();
  return sender.type() == IPv4 && sender[0] == own[0] && sender[1] == own[1] && sender[2] == own[2];
}

// Send the browser to the page under the controller's own address. This is also what makes a
// phone in the own network offer the page by itself: its check for a sign-in page gets this
// answer.
void redirectToOwnAddress() {
  const String url = "http://" + (fromOwnNetwork() ? radio::ownAddress() : radio::homeAddress()).toString() + "/";
  server.sendHeader("Location", url);
  server.sendHeader("Cache-Control", "no-store");
  server.send(302, "text/html", "<a href=\"" + url + "\">Luminance</a>");
}

// For requests that only read. Answers the request itself when it returns false.
bool mayRead() {
  if (addressedToController()) return true;
  redirectToOwnAddress();
  return false;
}

// Requests that change something must come from the page or the app.
bool changeAllowed() { return addressedToController() && server.header(kRequiredHeader) == kRequiredValue; }

void sendRefusal() { sendError(403, "Changes are only accepted from the Luminance page or app."); }

// The same for a request without a file. Answers the request itself when it returns false.
bool mayChange() {
  if (changeAllowed()) return true;
  sendRefusal();
  return false;
}

void handlePage() {
  if (mayRead()) server.send_P(200, "text/html; charset=utf-8", kWebPage);
}

const char* overlayName(tree::Overlay overlay) {
  switch (overlay) {
    case tree::Overlay::Band:     return "band";
    case tree::Overlay::Locate:   return "led";
    case tree::Overlay::Identify: return "identify";
    case tree::Overlay::Order:    return "order";
    case tree::Overlay::Drawing:  return "drawing";
    case tree::Overlay::None:     break;
  }
  return "none";
}

const char* ownNetworkName(tree::WifiOrders::Own own) {
  switch (own) {
    case tree::WifiOrders::Own::Open:      return "open";
    case tree::WifiOrders::Own::Protected: return "protected";
    case tree::WifiOrders::Own::Off:       break;
  }
  return "off";
}

void addWifi(Json& json, const network::WifiState& wifi) {
  json.add("state", tree::joinStateName(wifi.link));
  json.add("attempt", tree::joinStateName(wifi.attempt));
  json.add("name", wifi.homeName);
  if (wifi.link == tree::JoinState::Connected) {
    json.add("ip", radio::homeAddress().toString());
    json.add("rssi", radio::signal());
  }
  json.add("own", ownNetworkName(wifi.own));
  json.add("ownName", wifi.ownName);
}

void handleStatus() {
  if (!mayRead()) return;
  const Status status = shared.status();
  const tree::Settings settings = shared.settings();
  const time_t now = time(nullptr);
  const bool clockSet = now >= kEarliestValidTime;

  Json json(1100);
  json.object();
  json.add("api", kApiVersion);
  json.add("id", network::id());
  json.add("name", network::name());
  json.add("host", network::host());
  json.add("version", LUMINANCE_VERSION);
  json.add("rev", shared.version());  // goes up with every change of a setting or an effect
  json.add("uptime", status.uptimeS);
  json.add("start", bootguard::startReason());
  json.add("heap", uint32_t(ESP.getFreeHeap()));
  json.add("heapLow", uint32_t(ESP.getMinFreeHeap()));
  json.add("clockSet", clockSet);
  if (clockSet) {
    struct tm local;
    localtime_r(&now, &local);
    json.add("time", int64_t(now));
    json.add("localMin", int32_t(local.tm_hour * 60 + local.tm_min));
  }
  json.add("timerWaiting", status.engine.timerWaiting);

  json.add("on", settings.get(tree::Setting::On) != 0);
  json.add("effect", tree::effectInfo(tree::EffectId(settings.get(tree::Setting::Effect))).key);
  json.add("brightness", settings.get(tree::Setting::Brightness));
  json.add("showing", scan.active() ? "scan" : overlayName(status.engine.overlay));
  json.add("leds", settings.get(tree::Setting::Leds));
  json.add("layoutId", status.layoutId);
  json.add("layoutDims", uint32_t(status.layoutDims));
  json.add("mA", int32_t(status.engine.estimatedMa + 0.5f));
  json.add("limitMa", settings.get(tree::Setting::SupplyMa));
  json.add("limited", status.engine.powerLimited);
  json.add("fps", uint32_t(status.fps));

  json.object("wifi");
  addWifi(json, network::wifi());
  json.endObject();
  json.endObject();
  sendJson(json);
}

void sendSettings() {
  const tree::Settings settings = shared.settings();
  Json json(1500);
  json.object();
  json.add("rev", shared.version());
  json.object("values");
  for (uint8_t i = 0; i < tree::kSettingCount; ++i) {
    json.add(tree::settingInfo(tree::Setting(i)).key, settings.get(tree::Setting(i)));
  }
  json.endObject();
  json.object("range");
  for (uint8_t i = 0; i < tree::kSettingCount; ++i) {
    const tree::SettingInfo& info = tree::settingInfo(tree::Setting(i));
    json.array(info.key).add(nullptr, info.lowest).add(nullptr, info.highest).endArray();
  }
  json.endObject();
  json.array("orders");  // the names of the colour orders, numbered as the setting "order"
  for (const char* order : {"RGB", "GRB", "BRG", "RBG", "GBR", "BGR"}) json.add(nullptr, order);
  json.endArray();
  json.array("ledPins");  // the pins that may be chosen
  for (uint8_t i = 0; i < tree::kLedPinCount; ++i) json.add(nullptr, uint32_t(tree::kLedPins[i]));
  json.endArray();
  json.add("name", network::name());
  json.add("timeZone", storage::timeZone());
  json.endObject();
  sendJson(json);
}

void handleGetSettings() {
  if (mayRead()) sendSettings();
}

// A POSIX rule such as EET-2EEST,M3.5.0/3,M10.5.0/4.
bool looksLikeTimeZone(const String& rule) {
  if (rule.length() < 4 || rule.length() > 60) return false;
  for (size_t i = 0; i < rule.length(); ++i) {
    if (!isalnum(uint8_t(rule[i])) && strchr("<>+-,./:", rule[i]) == nullptr) return false;
  }
  return true;
}

void handlePostSettings() {
  if (!mayChange()) return;

  // Check everything first: either the whole request is applied or none of it.
  bool given[tree::kSettingCount] = {};
  int32_t wanted[tree::kSettingCount] = {};
  for (int i = 0; i < server.args(); ++i) {
    const String key = server.argName(i), text = server.arg(i);
    if (key == "plain") continue;  // the server's own name for a raw request body
    if (key == "name") {
      if (text.isEmpty() || text.length() > 48) return sendError(400, "The name must have 1 to 48 bytes.");
      continue;
    }
    if (key == "timeZone") {
      if (!looksLikeTimeZone(text)) return sendError(400, "Not a time zone.");
      continue;
    }
    const tree::Setting setting = tree::settingByKey(key.c_str());
    int32_t value = 0;
    if (setting == tree::Setting::Count || !tree::parseInt(text.c_str(), value)) {
      return sendError(400, ("Not understood: " + key).c_str());
    }
    if (setting == tree::Setting::PinLed && !tree::ledPinAllowed(value)) {
      return sendError(400, "This pin cannot be used.");
    }
    given[uint8_t(setting)] = true;
    wanted[uint8_t(setting)] = value;
  }

  shared.change([&](Choices& choices) {
    for (uint8_t i = 0; i < tree::kSettingCount; ++i) {
      if (given[i]) choices.settings.set(tree::Setting(i), wanted[i]);
    }
  });
  if (server.hasArg("name")) network::setName(server.arg("name"));
  if (server.hasArg("timeZone")) network::setTimeZone(server.arg("timeZone"));
  sendSettings();
}

const char* kindName(tree::ParamKind kind) {
  switch (kind) {
    case tree::ParamKind::Range:   return "range";
    case tree::ParamKind::Choice:  return "choice";
    case tree::ParamKind::Color:   return "color";
    case tree::ParamKind::Palette: return "palette";
  }
  return "";
}

uint8_t channelByte(float value) { return value <= 0.0f ? 0 : value >= 255.0f ? 255 : uint8_t(value + 0.5f); }

// A long answer, sent part by part so that it never has to be in memory as a whole.
void handleEffects() {
  if (!mayRead()) return;
  const Choices choices = shared.choices();
  server.setContentLength(CONTENT_LENGTH_UNKNOWN);
  server.send(200, kJson, "");

  Json json(1600);
  json.object();
  json.add("rev", shared.version());
  json.add("text", choices.text);
  json.array("palettes");
  for (uint8_t i = 0; i < tree::kPaletteCount; ++i) {
    const tree::PaletteId id = tree::PaletteId(i);
    String colors;  // eight samples, for a small picture of it
    for (uint8_t c = 0; c < 8; ++c) {
      const tree::Color color = tree::paletteAt(id, float(c) / 7.0f);
      char hex[8];
      snprintf(hex, sizeof hex, "%02x%02x%02x", channelByte(color.r), channelByte(color.g), channelByte(color.b));
      colors += hex;
    }
    json.object().add("key", tree::paletteInfo(id).key).add("name", tree::paletteInfo(id).name).add("colors", colors);
    json.endObject();
  }
  json.endArray();
  server.sendContent(json.take());

  json.array("effects");
  for (uint8_t i = 0; i < tree::kEffectCount; ++i) {
    const tree::EffectInfo& info = tree::effectInfo(tree::EffectId(i));
    json.object();
    json.add("key", info.key).add("name", info.name).add("group", info.group).add("dims", uint32_t(info.dims));
    json.array("params");
    for (uint8_t p = 0; p < info.paramCount; ++p) {
      const tree::ParamInfo& param = info.params[p];
      json.object();
      json.add("key", param.key).add("name", param.name).add("kind", kindName(param.kind));
      json.add("min", param.lowest).add("max", param.highest).add("initial", param.initial);
      if (param.extra[0] != '\0') json.add(param.kind == tree::ParamKind::Choice ? "options" : "unit", param.extra);
      json.add("value", choices.params[i].value[p]);
      json.endObject();
    }
    json.endArray();
    json.endObject();
    server.sendContent(json.take());
  }
  json.endArray();
  json.endObject();
  server.sendContent(json.take());
  server.sendContent("");  // the end
}

void handlePostEffect() {
  if (!mayChange()) return;
  const tree::EffectId id = tree::effectByKey(server.arg("effect").c_str());
  if (id == tree::EffectId::Count) return sendError(400, "Unknown effect.");
  const tree::EffectInfo& info = tree::effectInfo(id);
  tree::ParamValues params = server.hasArg("reset") ? tree::initialParams(id) : shared.choices().params[uint8_t(id)];

  for (int i = 0; i < server.args(); ++i) {
    const String key = server.argName(i);
    if (key == "effect" || key == "reset" || key == "text" || key == "plain") continue;
    uint8_t p = 0;
    while (p < info.paramCount && key != info.params[p].key) ++p;
    int32_t value = 0;
    if (p == info.paramCount || !tree::parseInt(server.arg(i).c_str(), value)) {
      return sendError(400, ("Not understood: " + key).c_str());
    }
    params.value[p] = tree::limitParam(info.params[p], value);
  }

  const bool newText = server.hasArg("text");
  const String text = server.arg("text");
  shared.change([&](Choices& choices) {
    choices.params[uint8_t(id)] = params;
    choices.settings.set(tree::Setting::Effect, int32_t(id));
    choices.settings.set(tree::Setting::On, 1);
    if (newText) choices.setText(text.c_str());
  });
  Json json(40);
  json.object().add("ok", true).add("rev", shared.version()).endObject();
  sendJson(json);
}

void handleShow() {
  if (!mayChange()) return;
  const String what = server.arg("what");
  int32_t led = 0, seconds = 0;
  tree::parseInt(server.arg("led").c_str(), led);
  tree::parseInt(server.arg("seconds").c_str(), seconds);
  ShowRequest request;
  if (what == "band") {
    request.overlay = tree::Overlay::Band;
    if (seconds <= 0) seconds = 2 * int32_t(tree::kBandS);
  } else if (what == "led") {
    if (led < 0 || led >= tree::kMaxLeds) return sendError(400, "There is no such LED.");
    request.overlay = tree::Overlay::Locate;
    request.led = uint16_t(led);
    if (seconds <= 0) seconds = 60;
  } else if (what == "identify") {
    request.overlay = tree::Overlay::Identify;
    if (seconds <= 0) seconds = 4;
  } else if (what == "order") {
    request.overlay = tree::Overlay::Order;
    if (seconds <= 0) seconds = 60;
  } else if (what != "none") {
    return sendError(400, "what must be band, led, identify, order or none");
  }
  request.forMs = uint32_t(seconds < 600 ? seconds : 600) * 1000u;
  shared.show(request);
  sendOk();
}

void handleScan() {
  if (!mayChange()) return;
  if (server.arg("on") != "1") {
    scan.end();
    return sendOk();
  }
  const tree::Settings settings = shared.settings();
  tree::PowerModel power;
  power.supplyMa = float(settings.get(tree::Setting::SupplyMa));
  scan.begin(uint16_t(settings.get(tree::Setting::Leds)), power, millis());
  Json json(100);
  json.object();
  json.add("leds", settings.get(tree::Setting::Leds));
  json.add("pictures", uint32_t(tree::Scan::kPictures));
  json.add("level", uint32_t(scan.level()));                      // the brightest that is safe
  json.add("silence", uint32_t(tree::Scan::kSilenceMs / 1000u));  // seconds until the controller gives up
  json.endObject();
  sendJson(json);
}

// Called repeatedly while a file arrives: `start` when it begins, `add` for each piece of it. The
// answer has to wait for the end of the request (see received()): until then the server still holds
// the headers of the answer before.
template <typename Start, typename Add>
void receive(Arriving& upload, Start start, Add add) {
  HTTPUpload& part = server.upload();
  Problem problem;
  switch (part.status) {
    case UPLOAD_FILE_START:
      upload = Arriving();
      upload.state = Upload::Refused;
      if (!changeAllowed()) return;
      upload.state = Upload::Running;
      problem = start();
      break;
    case UPLOAD_FILE_WRITE:
      if (upload.state == Upload::Running) problem = add(part.buf, part.currentSize);
      break;
    case UPLOAD_FILE_END:
      if (upload.state == Upload::Running) upload.state = Upload::Received;
      break;
    case UPLOAD_FILE_ABORTED:
      upload = Arriving();
      break;
  }
  if (problem.code == 0) return;
  upload = Arriving();
  upload.state = Upload::Failed;
  upload.problem = problem;
}

// The same for a file that is collected in memory. The length of the request, which is a little
// larger than the file, says how much is needed.
void receiveInMemory(Arriving& upload, size_t longest) {
  receive(
      upload,
      [&]() -> Problem {
        const int length = server.clientContentLength();
        upload.room = length > 0 && size_t(length) < longest ? size_t(length) : longest;
        if (roomInMemory(upload.room)) upload.file.data.reset(new (std::nothrow) uint8_t[upload.room]);
        return upload.file.data != nullptr ? Problem{} : Problem{503, "Not enough memory."};
      },
      [&](const uint8_t* piece, size_t length) -> Problem {
        if (upload.file.length + length > upload.room) return {400, "The file is too long."};
        std::memcpy(upload.file.data.get() + upload.file.length, piece, length);
        upload.file.length += length;
        return {};
      });
}

// Whether a file has arrived, once the whole request is here. Answers the request itself when it
// returns false.
bool received(Arriving& upload) {
  const Upload outcome = upload.state;
  upload.state = Upload::None;
  if (outcome == Upload::Received) return true;
  if (outcome == Upload::Refused) {
    sendRefusal();
  } else if (outcome == Upload::Failed) {
    sendError(upload.problem.code, upload.problem.text);
  } else if (outcome == Upload::Running) {
    sendError(400, "The file did not arrive completely.");
  } else if (mayChange()) {
    sendError(400, "No file in the request.");
  }
  return false;
}

void handleGetLayout() {
  if (!mayRead()) return;
  const FileData file = storage::layout();
  if (file.length == 0) return sendError(404, "There is no map yet.");
  server.send_P(200, kBytes, reinterpret_cast<const char*>(file.data.get()), file.length);
}

void handleLayoutData() { receiveInMemory(layoutUpload, tree::kMaxMapFile); }

void handleLayoutDone() {
  if (!received(layoutUpload)) return;
  FileData file = std::move(layoutUpload.file);
  const tree::MapError error = tree::checkMap(file.data.get(), file.length);
  if (error != tree::MapError::None) return sendError(400, tree::mapErrorText(error));
  if (!storage::setLayout(file.data.get(), file.length)) return sendError(500, "The map could not be stored.");
  shared.giveLayout(std::move(file));
  sendOk();
}

// The place meant by a request, -1 if there is no such place.
int8_t filmSlot() {
  int32_t slot = -1;
  if (!tree::parseInt(server.arg("slot").c_str(), slot)) return -1;
  return slot >= 0 && slot < tree::kFilmSlots ? int8_t(slot) : -1;
}

constexpr char kNoSuchPlace[] = "There is no such place for a picture.";
constexpr char kNotStored[] = "The picture could not be stored.";

void handleFilms() {
  if (!mayRead()) return;
  Json json(1200);
  json.object();
  json.add("rev", shared.version());
  json.add("slots", uint32_t(tree::kFilmSlots));
  json.add("longest", uint32_t(tree::kMaxFilmFile));  // bytes
  json.array("films");
  for (uint8_t slot = 0; slot < tree::kFilmSlots; ++slot) {
    const storage::FilmEntry& film = storage::filmEntry(slot);
    if (film.bytes == 0) continue;
    const tree::FilmHeader& header = film.header;
    json.object();
    json.add("slot", uint32_t(slot)).add("id", header.crc).add("bytes", uint32_t(film.bytes));
    json.add("width", uint32_t(header.width)).add("height", uint32_t(header.height)).add("frames", uint32_t(header.frames));
    json.endObject();
  }
  json.endArray();
  json.endObject();
  sendJson(json);
}

void handleGetFilm() {
  if (!mayRead()) return;
  const int8_t slot = filmSlot();
  File file = slot >= 0 ? storage::openFilm(uint8_t(slot)) : File();
  if (!file) return sendError(404, "There is no picture in this place.");
  server.streamFile(file, kBytes);
}

// A picture goes piece by piece to the flash memory: there may not be room for it in the other one
// beside the picture that is shown.
void handleFilmData() {
  receive(
      filmUpload,
      []() -> Problem {
        if (filmSlot() < 0) return {400, kNoSuchPlace};
        if (server.clientContentLength() > int(tree::kMaxFilmFile) + 1024) return {400, "The file is too long."};
        return filmWriter.begin() ? Problem{} : Problem{500, kNotStored};
      },
      [](const uint8_t* piece, size_t length) { return filmWriter.add(piece, length) ? Problem{} : Problem{500, kNotStored}; });
}

void handleFilmDone() {
  if (!received(filmUpload)) return filmWriter.cancel();
  const tree::FilmError error = filmWriter.problem();
  if (error != tree::FilmError::None) {
    filmWriter.cancel();
    return sendError(400, tree::filmErrorText(error));
  }
  if (!filmWriter.finish(uint8_t(filmSlot()))) return sendError(500, kNotStored);
  network::filmChanged();
  sendOk();
}

void handleDeleteFilm() {
  if (!mayChange()) return;
  const int8_t slot = filmSlot();
  if (slot < 0) return sendError(400, kNoSuchPlace);
  storage::forgetFilm(uint8_t(slot));
  network::filmChanged();
  sendOk();
}

void handleDrawingData() { receiveInMemory(drawingUpload, tree::kMaxFilmFile); }

void handleDrawingDone() {
  if (!received(drawingUpload)) return;
  Drawing drawing;
  drawing.file = std::move(drawingUpload.file);
  const tree::FilmError error = tree::checkFilm(drawing.file.data.get(), drawing.file.length);
  if (error != tree::FilmError::None) return sendError(400, tree::filmErrorText(error));
  int32_t seconds = 0;
  tree::parseInt(server.arg("seconds").c_str(), seconds);
  drawing.forMs = uint32_t(seconds <= 0 ? 60 : seconds < 600 ? seconds : 600) * 1000u;
  shared.giveDrawing(std::move(drawing));
  sendOk();
}

void handleLive() {
  if (!mayRead()) return;
  static uint8_t rgb[size_t(tree::kMaxLeds) * 3];
  const uint16_t leds = shared.picture(rgb);
  server.sendHeader("Cache-Control", "no-store");
  server.send_P(200, kBytes, reinterpret_cast<const char*>(rgb), size_t(leds) * 3);
}

void handleNetworks() {
  if (!mayRead()) return;
  if (server.arg("search") == "1") radio::search();
  Json json(900);
  json.object();
  json.add("searching", radio::searching());
  json.array("networks");
  for (const radio::Neighbour& one : radio::neighbours()) {
    json.object().add("name", one.name).add("rssi", one.signal).add("open", one.open).endObject();
  }
  json.endArray();
  json.endObject();
  sendJson(json);
}

void handleGetWifi() {
  if (!mayRead()) return;
  const network::WifiState wifi = network::wifi();
  Json json(300);
  json.object();
  addWifi(json, wifi);
  json.add("ownPassword", wifi.ownPassword);  // the password of the home network is never sent
  json.add("host", network::host());
  json.endObject();
  sendJson(json);
}

void handlePostWifi() {
  if (!mayChange()) return;
  const String name = server.arg("name"), password = server.arg("password");
  if (name.isEmpty() || name.length() > 32) return sendError(400, "The network name must have 1 to 32 characters.");
  if (!password.isEmpty() && (password.length() < 8 || password.length() > 63)) {
    return sendError(400, "A Wi-Fi password has 8 to 63 characters.");
  }
  network::joinHome(name, password);
  sendOk();
}

void handleTime() {
  if (!mayChange()) return;
  // Seconds since 1970 have ten digits, one more than parseInt() takes.
  const int64_t utc = strtoll(server.arg("utc").c_str(), nullptr, 10);
  if (utc < int64_t(kEarliestValidTime) || utc > 4102444800LL) return sendError(400, "Not a usable time.");
  network::setTime(utc);
  sendOk();
}

void handleReset() {
  if (!mayChange()) return;
  const String what = server.arg("what");
  if (what == "wifi") {
    sendOk();
    network::forgetHome();
  } else if (what == "layout") {
    storage::forgetLayout();
    shared.giveLayout(FileData());
    sendOk();
  } else if (what == "effects") {
    shared.change([](Choices& choices) {
      for (uint8_t i = 0; i < tree::kEffectCount; ++i) choices.params[i] = tree::initialParams(tree::EffectId(i));
    });
    sendOk();
  } else if (what == "all") {
    sendOk();
    network::forgetEverything();
  } else {
    sendError(400, "what must be wifi, layout, effects or all");
  }
}

void handleRestart() {
  if (!mayChange()) return;
  sendOk();
  network::restartSoon();
}

// Called repeatedly while the firmware file arrives. The new firmware is written to the
// spare firmware slot; the running one stays untouched. Only when the whole file has
// arrived and passed the chip's integrity check does the controller switch to it.
void handleUpdateData() {
  HTTPUpload& part = server.upload();
  switch (part.status) {
    case UPLOAD_FILE_START:
      if (!changeAllowed()) {
        firmwareState = Upload::Refused;
      } else if (Update.begin(UPDATE_SIZE_UNKNOWN)) {
        firmwareState = Upload::Running;
        Serial.println("Firmware update started");
      } else {
        firmwareState = Upload::Failed;
      }
      break;
    case UPLOAD_FILE_WRITE:
      if (firmwareState == Upload::Running && Update.write(part.buf, part.currentSize) != part.currentSize) {
        firmwareState = Upload::Failed;
      }
      break;
    case UPLOAD_FILE_END:
      if (firmwareState == Upload::Running) {
        firmwareState = Update.end(true) ? Upload::Received : Upload::Failed;
        Serial.printf("Firmware update %s, %u bytes\n",
                      firmwareState == Upload::Received ? "received" : "failed", unsigned(part.totalSize));
      }
      break;
    case UPLOAD_FILE_ABORTED:
      if (firmwareState == Upload::Running) Update.abort();
      firmwareState = Upload::None;
      break;
  }
}

// Called once, after the whole request has been received.
void handleUpdateDone() {
  const Upload outcome = firmwareState;
  firmwareState = Upload::None;
  switch (outcome) {
    case Upload::Refused:
      sendRefusal();
      break;
    case Upload::Received:
      sendOk();
      network::restartSoon();
      break;
    case Upload::Running:  // the file was cut short
      Update.abort();
      sendError(400, "The firmware file did not arrive completely.");
      break;
    case Upload::Failed:
      sendError(500, Update.hasError() ? Update.errorString() : "Could not start the update.");
      break;
    case Upload::None:
      if (mayChange()) sendError(400, "No firmware file in the request.");
      break;
  }
}

void handleNotFound() {
  if (fromOwnNetwork()) {
    redirectToOwnAddress();  // in the own network every address leads to the page
  } else {
    sendError(404, "Not found");
  }
}

}  // namespace

void begin() {
  // The server keeps only the request headers it is told about.
  static const char* headers[8];
  size_t count = 0;
  headers[count++] = kRequiredHeader;
  for (size_t i = 0; i < wledapp::kHeaderCount && count < 8; ++i) headers[count++] = wledapp::kHeaders[i];
  server.collectHeaders(headers, count);

  server.on("/", HTTP_GET, handlePage);
  server.on("/api/status", HTTP_GET, handleStatus);
  server.on("/api/settings", HTTP_GET, handleGetSettings);
  server.on("/api/settings", HTTP_POST, handlePostSettings);
  server.on("/api/effects", HTTP_GET, handleEffects);
  server.on("/api/effect", HTTP_POST, handlePostEffect);
  server.on("/api/show", HTTP_POST, handleShow);
  server.on("/api/scan", HTTP_POST, handleScan);
  server.on("/api/layout", HTTP_GET, handleGetLayout);
  server.on("/api/layout", HTTP_POST, handleLayoutDone, handleLayoutData);
  server.on("/api/films", HTTP_GET, handleFilms);
  server.on("/api/film", HTTP_GET, handleGetFilm);
  server.on("/api/film", HTTP_POST, handleFilmDone, handleFilmData);
  server.on("/api/film", HTTP_DELETE, handleDeleteFilm);
  server.on("/api/drawing", HTTP_POST, handleDrawingDone, handleDrawingData);
  server.on("/api/live", HTTP_GET, handleLive);
  server.on("/api/networks", HTTP_GET, handleNetworks);
  server.on("/api/wifi", HTTP_GET, handleGetWifi);
  server.on("/api/wifi", HTTP_POST, handlePostWifi);
  server.on("/api/time", HTTP_POST, handleTime);
  server.on("/api/reset", HTTP_POST, handleReset);
  server.on("/api/restart", HTTP_POST, handleRestart);
  server.on("/update", HTTP_POST, handleUpdateDone, handleUpdateData);
  wledapp::begin(server);
  server.onNotFound(handleNotFound);
  server.enableDelay(false);  // the network task has a pause of its own
  server.begin();
}

void poll() { server.poll(); }

}  // namespace web
