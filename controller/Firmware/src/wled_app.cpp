#include "wled_app.h"

#include <ESPmDNS.h>
#include <NetworkClient.h>
#include <SHA1Builder.h>
#include <mbedtls/base64.h>

#include <cmath>
#include <cstring>

#include "config.h"
#include "json_writer.h"
#include "network.h"
#include "radio.h"
#include "shared.h"
#include "tree/effects.h"
#include "tree/request_guard.h"
#include "tree/wled_api.h"

namespace wledapp {

const char* const kHeaders[] = {"Origin", "Upgrade", "Sec-WebSocket-Key", "Sec-WebSocket-Version"};
const size_t kHeaderCount = sizeof(kHeaders) / sizeof(kHeaders[0]);

namespace {

namespace wled = tree::wled;
namespace ws = tree::wled::ws;

constexpr char kJson[] = "application/json";
constexpr char kOwnHeader[] = "X-Requested-With";  // see web.cpp
constexpr char kOwnValue[] = "luminance";

constexpr size_t kMaxClients = 4;
constexpr size_t kReceiveBuffer = 512;    // the longest message is a scan picture of 152 bytes
constexpr uint32_t kCheckEveryMs = 1000;  // how often a change is looked for

WebServer* server = nullptr;

// What the WLED app shows.
struct Light {
  bool on = false;
  uint8_t bri = 0;
  uint8_t r = 0, g = 0, b = 0;

  bool operator!=(const Light& other) const {
    return on != other.on || bri != other.bri || r != other.r || g != other.g || b != other.b;
  }
};

struct Client {
  NetworkClient socket;
  bool used = false;
  uint32_t sinceMs = 0;
  uint8_t data[kReceiveBuffer];
  size_t have = 0;
};

Client clients[kMaxClients];
Light lastSent;
uint32_t lastCheckMs = 0;

uint8_t toByte(float value) { return value <= 0.0f ? 0 : value >= 255.0f ? 255 : uint8_t(lroundf(value)); }

// One colour that stands for an effect: its first own colour, or one out of its palette.
void effectColour(tree::EffectId id, const tree::ParamValues& params, Light& light) {
  const tree::EffectInfo& info = tree::effectInfo(id);
  for (uint8_t p = 0; p < info.paramCount; ++p) {
    if (info.params[p].kind == tree::ParamKind::Color) {
      light.r = uint8_t(params.value[p] >> 16);
      light.g = uint8_t(params.value[p] >> 8);
      light.b = uint8_t(params.value[p]);
      return;
    }
    if (info.params[p].kind == tree::ParamKind::Palette) {
      const tree::Color c = tree::paletteAt(tree::PaletteId(params.value[p]), 0.4f);
      light.r = toByte(c.r);
      light.g = toByte(c.g);
      light.b = toByte(c.b);
      return;
    }
  }
}

Light currentLight() {
  const Choices choices = shared.choices();
  const uint8_t effect = uint8_t(choices.settings.get(tree::Setting::Effect));
  Light light;
  light.on = choices.settings.get(tree::Setting::On) != 0;
  light.bri = wled::briFromPercent(choices.settings.get(tree::Setting::Brightness));
  effectColour(tree::EffectId(effect), choices.params[effect], light);
  return light;
}

// 0..100 from the Wi-Fi signal in dBm, the way WLED reports it.
int32_t signalQuality(int32_t rssi) {
  const int32_t quality = 2 * (rssi + 100);
  return quality < 0 ? 0 : quality > 100 ? 100 : quality;
}

void addState(Json& json, const Light& light, const char* key) {
  const uint32_t leds = uint32_t(shared.settings().get(tree::Setting::Leds));
  json.object(key);
  json.add("on", light.on);
  json.add("bri", uint32_t(light.bri));
  json.add("transition", uint32_t(7));
  json.add("ps", int32_t(-1));
  json.add("pl", int32_t(-1));
  json.add("mainseg", uint32_t(0));
  json.array("seg");
  json.object();
  json.add("id", uint32_t(0));
  json.add("start", uint32_t(0));
  json.add("stop", leds);
  json.add("len", leds);
  json.add("on", light.on);
  json.add("bri", uint32_t(255));
  json.array("col");
  json.array().add(nullptr, uint32_t(light.r)).add(nullptr, uint32_t(light.g)).add(nullptr, uint32_t(light.b)).endArray();
  json.endArray();
  json.add("sel", true);
  json.endObject();
  json.endArray();
  json.endObject();
}

void addInfo(Json& json, const char* key) {
  const Status status = shared.status();
  const tree::Settings settings = shared.settings();
  const bool connected = network::wifi().link == tree::JoinState::Connected;
  const int32_t rssi = connected ? radio::signal() : -100;
  uint32_t sockets = 0;
  for (const Client& client : clients) sockets += client.used ? 1 : 0;

  json.object(key);
  json.add("ver", LUMINANCE_VERSION);
  json.add("name", network::name());
  json.add("brand", "Luminance");
  json.add("product", "Christmas tree");
  json.add("arch", "esp32");
  json.add("mac", network::id());
  json.add("ip", connected ? radio::homeAddress().toString() : String(""));
  json.add("uptime", status.uptimeS);
  json.add("freeheap", uint32_t(ESP.getFreeHeap()));
  json.add("ws", sockets);
  json.add("live", false);
  // Bit 1 of "opt" says whether firmware can be installed over Wi-Fi. Reported as off, so
  // the app never offers to put WLED on the controller.
  json.add("opt", uint32_t(0));
  json.object("leds");
  json.add("count", settings.get(tree::Setting::Leds));
  json.add("pwr", int32_t(status.engine.estimatedMa + 0.5f));
  json.add("maxpwr", settings.get(tree::Setting::SupplyMa));
  json.add("fps", uint32_t(status.fps));
  json.add("maxseg", uint32_t(1));
  json.endObject();
  json.object("wifi");
  json.add("bssid", connected ? radio::routerId() : String(""));
  json.add("rssi", rssi);
  json.add("signal", signalQuality(rssi));
  json.add("channel", connected ? radio::channel() : int32_t(0));
  json.add("ap", network::wifi().own != tree::WifiOrders::Own::Off);
  json.endObject();
  json.endObject();
}

String stateAndInfo(const Light& light) {
  Json json(900);
  json.object();
  addState(json, light, "state");
  addInfo(json, "info");
  json.endObject();
  return json.text();
}

String stateOnly(const Light& light) {
  Json json(300);
  addState(json, light, nullptr);
  return json.text();
}

String infoOnly() {
  Json json(600);
  addInfo(json, nullptr);
  return json.text();
}

// Carry out what the app asks for.
void apply(const wled::StateRequest& request) {
  if (!request.hasOn && !request.hasBri) return;
  shared.change([&](Choices& choices) {
    tree::Settings& settings = choices.settings;
    const bool isOn = settings.get(tree::Setting::On) != 0;
    bool wantOn = isOn;
    if (request.hasOn) wantOn = request.toggle ? !isOn : request.on;
    if (request.hasBri && request.bri == 0) {
      wantOn = false;  // WLED's brightness 0 means off
    } else if (request.hasBri) {
      settings.set(tree::Setting::Brightness, wled::percentFromBri(request.bri));
    }
    settings.set(tree::Setting::On, wantOn ? 1 : 0);
  });
}

void sendFrame(Client& client, uint8_t opcode, const uint8_t* payload, size_t length) {
  uint8_t frame[10 + tree::Scan::kAnswerBytes];
  const size_t headerLength = ws::writeHeader(opcode, length, frame);
  if (headerLength + length <= sizeof frame) {  // a short one in a single packet
    if (length > 0) std::memcpy(frame + headerLength, payload, length);
    client.socket.write(frame, headerLength + length);
    return;
  }
  client.socket.write(frame, headerLength);
  client.socket.write(payload, length);
}

void sendText(Client& client, const String& text) {
  sendFrame(client, ws::kText, reinterpret_cast<const uint8_t*>(text.c_str()), text.length());
}

void drop(Client& client) {
  client.socket.stop();
  client.used = false;
  client.have = 0;
}

void broadcast(const Light& light) {
  lastSent = light;
  const String text = stateAndInfo(light);
  for (Client& client : clients) {
    if (client.used) sendText(client, text);
  }
}

// Like web.cpp's rules, with one difference: the WLED app cannot add our own header, so a
// request without it is accepted if it does not come from a web page of another site (see
// tree::wled::originAllowed).
bool mayRead() { return tree::hostIsOwn(server->hostHeader().c_str(), network::host().c_str()); }

bool mayChange() {
  if (!mayRead()) return false;
  if (server->header(kOwnHeader) == kOwnValue) return true;
  return wled::originAllowed(server->header("Origin").c_str(), server->hostHeader().c_str());
}

void refuse() { server->send(403, "text/plain", "Not allowed."); }

void handleStateAndInfo() {
  if (mayRead()) server->send(200, kJson, stateAndInfo(currentLight()));
  else refuse();
}

void handleState() {
  if (mayRead()) server->send(200, kJson, stateOnly(currentLight()));
  else refuse();
}

void handleInfo() {
  if (mayRead()) server->send(200, kJson, infoOnly());
  else refuse();
}

void handlePostState() {
  if (!mayChange()) {
    refuse();
    return;
  }
  const String body = server->arg("plain");
  wled::StateRequest request;
  if (!wled::parseStateRequest(body.c_str(), body.length(), request)) {
    server->send(400, kJson, "{\"error\":9}");
    return;
  }
  apply(request);
  const Light light = currentLight();
  server->send(200, kJson, stateOnly(light));
  if (light != lastSent) broadcast(light);
}

// RFC 6455: the answer to the key proves that this server understood the request.
String acceptKey(const String& key) {
  const String text = key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
  uint8_t digest[20];
  SHA1Builder sha;
  sha.begin();
  sha.add(reinterpret_cast<const uint8_t*>(text.c_str()), text.length());
  sha.calculate();
  sha.getBytes(digest);
  uint8_t encoded[32];
  size_t length = 0;
  mbedtls_base64_encode(encoded, sizeof(encoded), &length, digest, sizeof(digest));
  return String(reinterpret_cast<const char*>(encoded)).substring(0, length);
}

void handleWebSocket() {
  if (!mayChange()) {
    refuse();
    return;
  }
  String upgrade = server->header("Upgrade");
  upgrade.toLowerCase();
  const String key = server->header("Sec-WebSocket-Key");
  if (upgrade != "websocket" || key.isEmpty() || server->header("Sec-WebSocket-Version") != "13") {
    server->send(400, "text/plain", "WebSocket only.");
    return;
  }

  // A free place, or else the connection open the longest, most likely a phone gone away.
  Client* slot = nullptr;
  for (Client& client : clients) {
    if (!client.used) {
      slot = &client;
      break;
    }
    if (slot == nullptr || client.sinceMs < slot->sinceMs) slot = &client;
  }
  if (slot->used) drop(*slot);

  // From here on the connection belongs to this file: the server lets go of it after this
  // function returns, without closing it.
  slot->socket = server->client();
  slot->used = true;
  slot->sinceMs = millis();
  slot->have = 0;
  slot->socket.setNoDelay(true);
  slot->socket.print(String("HTTP/1.1 101 Switching Protocols\r\n"
                            "Upgrade: websocket\r\n"
                            "Connection: Upgrade\r\n"
                            "Sec-WebSocket-Accept: ") +
                     acceptKey(key) + "\r\n\r\n");
  sendText(*slot, stateAndInfo(currentLight()));
}

// Read what has arrived from one client and act on every complete message.
void serve(Client& client) {
  if (!client.socket.connected()) {
    drop(client);
    return;
  }
  const int available = client.socket.available();
  if (available > 0 && client.have < kReceiveBuffer) {
    const int got = client.socket.read(client.data + client.have, kReceiveBuffer - client.have);
    if (got > 0) client.have += size_t(got);
  }

  while (client.have > 0) {
    ws::FrameHeader frame;
    const ws::Parse parse = ws::parseHeader(client.data, client.have, frame);
    if (parse == ws::Parse::NeedMore) {
      if (client.have == kReceiveBuffer) drop(client);
      return;
    }
    const uint64_t total = frame.headerLength + frame.payloadLength;
    if (parse == ws::Parse::Invalid || !frame.masked || total > kReceiveBuffer) {
      drop(client);  // not following the rules, or longer than any message we know
      return;
    }
    if (client.have < total) return;  // the rest is still on its way

    uint8_t* payload = client.data + frame.headerLength;
    const size_t length = size_t(frame.payloadLength);
    ws::unmask(payload, length, frame.mask);
    switch (frame.opcode) {
      case ws::kBinary:
        if (frame.fin) scan.message(payload, length, millis());
        break;
      case ws::kText:
        if (frame.fin) {
          wled::StateRequest request;
          if (wled::parseStateRequest(reinterpret_cast<const char*>(payload), length, request)) {
            apply(request);
            broadcast(currentLight());  // the app waits for the new state as its answer
          }
        }
        break;
      case ws::kPing:
        sendFrame(client, ws::kPong, payload, length);
        break;
      case ws::kClose:
        sendFrame(client, ws::kClose, payload, length < 2 ? length : 2);
        drop(client);
        return;
      default:
        break;  // pongs, and split messages, which neither app sends
    }
    memmove(client.data, client.data + total, client.have - size_t(total));
    client.have -= size_t(total);
  }
}

}  // namespace

void begin(WebServer& webServer) {
  server = &webServer;
  server->on("/json", HTTP_GET, handleStateAndInfo);
  server->on("/json/si", HTTP_GET, handleStateAndInfo);
  server->on("/json/state", HTTP_GET, handleState);
  server->on("/json/info", HTTP_GET, handleInfo);
  server->on("/json", HTTP_POST, handlePostState);
  server->on("/json/state", HTTP_POST, handlePostState);
  server->on("/json/si", HTTP_POST, handlePostState);
  server->on("/ws", HTTP_GET, handleWebSocket);
}

void poll() {
  for (Client& client : clients) {
    if (client.used) serve(client);
  }

  // The LEDs show a picture of the scan: say so at once.
  uint8_t answer[tree::Scan::kAnswerBytes];
  if (scan.takeAnswer(answer)) {
    for (Client& client : clients) {
      if (client.used) sendFrame(client, ws::kBinary, answer, sizeof answer);
    }
  }

  // Changes made on the page, in the Luminance app or by the timer.
  const uint32_t nowMs = millis();
  if (nowMs - lastCheckMs >= kCheckEveryMs && !scan.active()) {
    lastCheckMs = nowMs;
    bool anyone = false;
    for (const Client& client : clients) anyone |= client.used;
    if (anyone) {
      const Light light = currentLight();
      if (light != lastSent) broadcast(light);
    }
  }
}

void announce(const String& id) {
  MDNS.addService("wled", "tcp", 80);
  MDNS.addServiceTxt("wled", "tcp", "mac", id.c_str());
}

}  // namespace wledapp
