#pragma once

#include <WebServer.h>

// The live connection (/ws), and what the WLED phone app needs to list the tree next to real
// WLED lights, with an on/off switch, a brightness slider and a colour; tapped, it shows the
// page of the controller.
//
//   GET  /json, /json/si   state and info together
//   GET  /json/state       on/off, brightness, colour
//   GET  /json/info        name, version, LEDs, Wi-Fi signal; firmware updates reported as off
//   POST /json/state       {"on":true|false|"t"} and/or {"bri":0..255}
//   GET  /ws               WebSocket. Text messages: the same state and info whenever they
//                          change, and the same requests as POST /json/state. Binary messages:
//                          the pictures of scan mode, see tree/scan.h
//
// The app cannot install firmware: it is told that updates are switched off, and the
// update page only takes files from the Luminance page anyway (see web.cpp).
namespace wledapp {

// The request headers this needs; web.cpp collects them together with its own.
extern const char* const kHeaders[];
extern const size_t kHeaderCount;

// Add the routes above to the server.
void begin(WebServer& server);

// Look after the WebSocket connections. Call often, from the network task.
void poll();

// Tell the Wi-Fi that a WLED light is here, the way the app looks for one. Call after
// MDNS.begin().
void announce(const String& id);

}  // namespace wledapp
