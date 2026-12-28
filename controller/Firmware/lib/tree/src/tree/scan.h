#pragma once

#include <atomic>
#include <cstddef>
#include <cstdint>

#include "tree/led_map.h"
#include "tree/renderer.h"

namespace tree {

// Scan mode. The phone loads coded pictures, two bits for each LED, and then only says "show
// number n". The answer goes out once the LEDs really show the picture, so the phone never
// photographs the one before it, however slow the Wi-Fi is.
//
// Messages are binary (WebSocket /ws); numbers of two and four bytes start with the lowest.
//
//   phone to controller
//     01 picture data...      load a picture: LED i has the bits (i & 3) * 2 of byte i >> 2
//     02 picture seq(2)       show it; `seq` (from 1) comes back in the answer
//     03 r g b (4 times)      the four colours the two bits stand for
//     04                      end of the scan
//   controller to phone
//     82 status seq(2) time(4)   status 0: shown since `time` (microseconds of the
//                                controller's clock), 1: this picture was never loaded
constexpr size_t scanPictureBytes(uint16_t leds) { return size_t(leds + 3) / 4; }

class Scan {
 public:
  static constexpr uint8_t kPictures = 20;       // 16 are needed: dark, red, green, blue and 12 of the code
  static constexpr uint32_t kSilenceMs = 60000;  // without a message for so long the phone is gone
  static constexpr size_t kAnswerBytes = 8;

  enum Message : uint8_t { kLoad = 0x01, kShow = 0x02, kPalette = 0x03, kEnd = 0x04, kShown = 0x82 };
  enum Status : uint8_t { kOk = 0, kNotLoaded = 1 };

  // Start and end, asked for over /api/scan. Starting shows darkness until the first picture.
  void begin(uint16_t leds, const PowerModel& power, uint32_t nowMs);
  void end() { active_ = false; }
  bool active() const { return active_; }
  uint8_t level() const { return level_; }  // the highest value that is safe with all LEDs on

  // Network task: one binary message. False if it makes no sense; a scan is not started by it.
  bool message(const uint8_t* data, size_t length, uint32_t nowMs);

  // Network task: true if an answer is waiting. Copies it into `out` (kAnswerBytes).
  bool takeAnswer(uint8_t* out);

  // Lights task: true if a new picture is to be shown; draws it into `rgb`.
  bool draw(uint8_t* rgb);
  // Lights task: the LEDs show the picture of the last draw() since `timeUs`.
  void shown(uint32_t timeUs);

  // Ends the scan when the phone has gone. Returns true while it goes on.
  bool tick(uint32_t nowMs);

 private:
  void answer(uint8_t status, uint16_t seq, uint32_t timeUs);

  std::atomic<bool> active_{false};
  std::atomic<bool> answerReady_{false};
  std::atomic<int16_t> wanted_{-1};
  uint16_t leds_ = 0;
  uint8_t level_ = 0;
  uint32_t loaded_ = 0;  // a bit for each picture
  uint32_t lastMessageMs_ = 0;
  uint16_t seq_ = 0;
  uint8_t palette_[4][3] = {};
  uint8_t answer_[kAnswerBytes] = {};
  uint8_t pictures_[kPictures][scanPictureBytes(kMaxLeds)] = {};
};

}  // namespace tree
