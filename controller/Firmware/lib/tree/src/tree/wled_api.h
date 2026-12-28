#pragma once

#include <cstddef>
#include <cstdint>

// The parts of WLED's API that the WLED phone app uses, so that the app lists the tree
// among its lights (src/wled_app.cpp). The app finds the controller, shows it with an
// on/off switch, a brightness slider and a colour, and opens the page of the controller when tapped.
//
// This file holds the parts that need no hardware: brightness in WLED's terms, reading
// what the app asks for, WebSocket frames, and checking where a request comes from.
namespace tree {
namespace wled {

// WLED brightness is 0..255; the brightness setting is 1..100 percent.
uint8_t briFromPercent(int32_t percent);
int32_t percentFromBri(int32_t bri);  // bri >= 1; never less than 1 percent

// What a message from the app asks for. Only the top level of the JSON object counts:
// {"on":true}, {"on":false}, {"on":"t"} (toggle), {"bri":128}, or several at once.
// Anything else in it is ignored.
struct StateRequest {
  bool hasOn = false;
  bool on = false;
  bool toggle = false;
  bool hasBri = false;
  int32_t bri = 0;
};

// False if the text is not a JSON object.
bool parseStateRequest(const char* json, size_t length, StateRequest& request);

// WebSocket frames (RFC 6455).
namespace ws {

enum Opcode : uint8_t { kContinuation = 0x0, kText = 0x1, kBinary = 0x2, kClose = 0x8, kPing = 0x9, kPong = 0xA };

struct FrameHeader {
  bool fin = false;
  uint8_t opcode = 0;
  bool masked = false;
  uint8_t mask[4] = {};
  uint64_t payloadLength = 0;
  size_t headerLength = 0;  // bytes before the payload
};

enum class Parse : uint8_t { NeedMore, Ok, Invalid };

// Read a frame header from the first `length` bytes received.
Parse parseHeader(const uint8_t* data, size_t length, FrameHeader& header);

// Undo the masking every frame from a client carries; `offset` is the position of
// data[0] within the payload.
void unmask(uint8_t* data, size_t length, const uint8_t mask[4], size_t offset = 0);

// Header of a single, unmasked frame from the controller. `out` needs 10 bytes; returns
// the number written.
size_t writeHeader(uint8_t opcode, size_t payloadLength, uint8_t* out);

}  // namespace ws

// May a request that changes something, sent without the header of the controller's own page, be
// accepted? Phone apps send no Origin header. Browsers always send one with a WebSocket
// or a POST, naming the site whose page made the request; only a page from the
// controller itself, the same address as the Host header, may make changes. So a page
// from another site, opened on a phone in the same Wi-Fi, cannot switch the tree off.
bool originAllowed(const char* origin, const char* host);

}  // namespace wled
}  // namespace tree
