// What the WLED phone app sends and expects: brightness, its state messages, WebSocket
// frames, and which senders may change things.

#include <unity.h>

#include <cstring>

#include "tree/wled_api.h"

using namespace tree::wled;

namespace {

StateRequest parse(const char* json) {
  StateRequest request;
  TEST_ASSERT_TRUE_MESSAGE(parseStateRequest(json, strlen(json), request), json);
  return request;
}

bool parses(const char* json) {
  StateRequest request;
  return parseStateRequest(json, strlen(json), request);
}

}  // namespace

void test_brightness_round_trip() {
  // Every percentage survives the way to WLED's 0..255 and back.
  for (int32_t percent = 1; percent <= 100; ++percent) {
    TEST_ASSERT_EQUAL_INT32(percent, percentFromBri(briFromPercent(percent)));
  }
  TEST_ASSERT_EQUAL_UINT8(255, briFromPercent(100));
  TEST_ASSERT_EQUAL_UINT8(3, briFromPercent(1));
  TEST_ASSERT_EQUAL_INT32(100, percentFromBri(255));
  TEST_ASSERT_EQUAL_INT32(1, percentFromBri(1));  // the dimmest slider position is not "off"
  TEST_ASSERT_EQUAL_INT32(50, percentFromBri(128));
}

void test_state_messages_from_the_app() {
  StateRequest r = parse("{\"on\":true,\"v\":true}");
  TEST_ASSERT_TRUE(r.hasOn);
  TEST_ASSERT_TRUE(r.on);
  TEST_ASSERT_FALSE(r.hasBri);

  r = parse("{\"on\":false}");
  TEST_ASSERT_TRUE(r.hasOn);
  TEST_ASSERT_FALSE(r.on);

  r = parse(" { \"bri\" : 128 , \"v\" : true } ");
  TEST_ASSERT_FALSE(r.hasOn);
  TEST_ASSERT_TRUE(r.hasBri);
  TEST_ASSERT_EQUAL_INT32(128, r.bri);

  r = parse("{\"on\":\"t\"}");
  TEST_ASSERT_TRUE(r.hasOn);
  TEST_ASSERT_TRUE(r.toggle);

  r = parse("{\"bri\":999}");
  TEST_ASSERT_EQUAL_INT32(255, r.bri);
}

void test_only_the_top_level_counts() {
  // A segment's own "on" and "bri" belong to WLED's segments, which the tree does not have.
  StateRequest r = parse("{\"seg\":[{\"on\":false,\"bri\":5}],\"bri\":200}");
  TEST_ASSERT_FALSE(r.hasOn);
  TEST_ASSERT_TRUE(r.hasBri);
  TEST_ASSERT_EQUAL_INT32(200, r.bri);

  // Text that merely looks like a key inside a string value.
  r = parse("{\"name\":\"\\\"on\\\":false\",\"x\":{\"on\":false}}");
  TEST_ASSERT_FALSE(r.hasOn);
}

void test_what_is_not_a_state_message() {
  TEST_ASSERT_FALSE(parses(""));
  TEST_ASSERT_FALSE(parses("[1,2]"));
  TEST_ASSERT_FALSE(parses("{\"on\":true"));
  TEST_ASSERT_FALSE(parses("{\"on"));
  TEST_ASSERT_TRUE(parses("{}"));
}

void test_websocket_frames_from_a_client() {
  // "Hello", masked, as in RFC 6455 section 5.7.
  uint8_t frame[] = {0x81, 0x85, 0x37, 0xfa, 0x21, 0x3d, 0x7f, 0x9f, 0x4d, 0x51, 0x58};
  ws::FrameHeader header;
  for (size_t have = 0; have < 6; ++have) {
    TEST_ASSERT_EQUAL(int(ws::Parse::NeedMore), int(ws::parseHeader(frame, have, header)));
  }
  TEST_ASSERT_EQUAL(int(ws::Parse::Ok), int(ws::parseHeader(frame, sizeof(frame), header)));
  TEST_ASSERT_TRUE(header.fin);
  TEST_ASSERT_EQUAL_UINT8(ws::kText, header.opcode);
  TEST_ASSERT_TRUE(header.masked);
  TEST_ASSERT_EQUAL_UINT32(5, uint32_t(header.payloadLength));
  TEST_ASSERT_EQUAL_size_t(6, header.headerLength);
  uint8_t* payload = frame + header.headerLength;
  ws::unmask(payload, 5, header.mask);
  TEST_ASSERT_EQUAL_MEMORY("Hello", payload, 5);

  // Unmasking in pieces gives the same as in one go.
  uint8_t again[] = {0x7f, 0x9f, 0x4d, 0x51, 0x58};
  ws::unmask(again, 2, header.mask, 0);
  ws::unmask(again + 2, 3, header.mask, 2);
  TEST_ASSERT_EQUAL_MEMORY("Hello", again, 5);

  // A 300-byte payload uses the 16-bit length.
  const uint8_t medium[] = {0x81, 0xFE, 0x01, 0x2C, 1, 2, 3, 4};
  TEST_ASSERT_EQUAL(int(ws::Parse::Ok), int(ws::parseHeader(medium, sizeof(medium), header)));
  TEST_ASSERT_EQUAL_UINT32(300, uint32_t(header.payloadLength));
  TEST_ASSERT_EQUAL_size_t(8, header.headerLength);
}

void test_frames_that_break_the_rules() {
  ws::FrameHeader header;
  const uint8_t extension[] = {0xC1, 0x80, 0, 0, 0, 0};  // compression bit set
  TEST_ASSERT_EQUAL(int(ws::Parse::Invalid), int(ws::parseHeader(extension, sizeof(extension), header)));
  const uint8_t unknown[] = {0x83, 0x80, 0, 0, 0, 0};  // opcode 3 is reserved
  TEST_ASSERT_EQUAL(int(ws::Parse::Invalid), int(ws::parseHeader(unknown, sizeof(unknown), header)));
  const uint8_t splitPing[] = {0x09, 0x80, 0, 0, 0, 0};  // control frames are never split
  TEST_ASSERT_EQUAL(int(ws::Parse::Invalid), int(ws::parseHeader(splitPing, sizeof(splitPing), header)));
  const uint8_t bigPing[] = {0x89, 0xFE, 0x00, 0x7E, 0, 0, 0, 0};  // 126 bytes is too long
  TEST_ASSERT_EQUAL(int(ws::Parse::Invalid), int(ws::parseHeader(bigPing, sizeof(bigPing), header)));
}

void test_websocket_frames_to_a_client() {
  uint8_t out[10];
  TEST_ASSERT_EQUAL_size_t(2, ws::writeHeader(ws::kText, 5, out));
  TEST_ASSERT_EQUAL_HEX8(0x81, out[0]);
  TEST_ASSERT_EQUAL_HEX8(0x05, out[1]);

  TEST_ASSERT_EQUAL_size_t(4, ws::writeHeader(ws::kText, 600, out));
  TEST_ASSERT_EQUAL_HEX8(126, out[1]);
  TEST_ASSERT_EQUAL_HEX8(0x02, out[2]);
  TEST_ASSERT_EQUAL_HEX8(0x58, out[3]);

  TEST_ASSERT_EQUAL_size_t(10, ws::writeHeader(ws::kBinary, 70000, out));
  TEST_ASSERT_EQUAL_HEX8(0x82, out[0]);
  TEST_ASSERT_EQUAL_HEX8(127, out[1]);
  TEST_ASSERT_EQUAL_HEX8(0x01, out[7]);
  TEST_ASSERT_EQUAL_HEX8(0x11, out[8]);
  TEST_ASSERT_EQUAL_HEX8(0x70, out[9]);

  // What the controller writes, it reads back the same way.
  ws::FrameHeader header;
  ws::writeHeader(ws::kPong, 3, out);
  TEST_ASSERT_EQUAL(int(ws::Parse::Ok), int(ws::parseHeader(out, 2, header)));
  TEST_ASSERT_EQUAL_UINT8(ws::kPong, header.opcode);
  TEST_ASSERT_FALSE(header.masked);
}

void test_who_may_change_things() {
  // The phone app: no Origin header.
  TEST_ASSERT_TRUE(originAllowed(nullptr, "192.168.1.33"));
  TEST_ASSERT_TRUE(originAllowed("", "192.168.1.33"));
  // The controller's own page.
  TEST_ASSERT_TRUE(originAllowed("http://192.168.1.33", "192.168.1.33"));
  TEST_ASSERT_TRUE(originAllowed("http://Luminance.local", "luminance.local"));
  // Pages from anywhere else, even from another address in numbers.
  TEST_ASSERT_FALSE(originAllowed("http://192.168.1.34", "192.168.1.33"));
  TEST_ASSERT_FALSE(originAllowed("http://192.168.1.3", "192.168.1.33"));
  TEST_ASSERT_FALSE(originAllowed("https://192.168.1.33", "192.168.1.33"));
  TEST_ASSERT_FALSE(originAllowed("http://192.168.1.33.example.com", "192.168.1.33"));
  TEST_ASSERT_FALSE(originAllowed("null", "192.168.1.33"));
  TEST_ASSERT_FALSE(originAllowed("http://192.168.1.33", ""));
}

void setUp() {}
void tearDown() {}

int main() {
  UNITY_BEGIN();
  RUN_TEST(test_brightness_round_trip);
  RUN_TEST(test_state_messages_from_the_app);
  RUN_TEST(test_only_the_top_level_counts);
  RUN_TEST(test_what_is_not_a_state_message);
  RUN_TEST(test_websocket_frames_from_a_client);
  RUN_TEST(test_frames_that_break_the_rules);
  RUN_TEST(test_websocket_frames_to_a_client);
  RUN_TEST(test_who_may_change_things);
  return UNITY_END();
}
