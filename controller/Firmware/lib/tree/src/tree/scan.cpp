#include "tree/scan.h"

#include <cstring>

namespace tree {

void Scan::begin(uint16_t leds, const PowerModel& power, uint32_t nowMs) {
  leds_ = leds <= kMaxLeds ? leds : kMaxLeds;
  level_ = safeLevel(leds_, power);
  loaded_ = 1;  // picture 0 is darkness until the phone loads something else
  std::memset(pictures_[0], 0, sizeof pictures_[0]);
  std::memset(palette_, 0, sizeof palette_);
  for (uint8_t i = 1; i < 4; ++i) palette_[i][i - 1] = level_ < 20 ? level_ : 20;
  lastMessageMs_ = nowMs;
  answerReady_ = false;
  seq_ = 0;
  wanted_ = 0;
  active_ = true;
}

bool Scan::message(const uint8_t* data, size_t length, uint32_t nowMs) {
  if (length < 1 || !active_) return false;
  const uint8_t picture = length > 1 ? data[1] : 0;
  switch (data[0]) {
    case kLoad: {
      const size_t bytes = scanPictureBytes(leds_);
      if (length != 2 + bytes || picture >= kPictures) return false;
      std::memcpy(pictures_[picture], data + 2, bytes);
      loaded_ |= uint32_t(1) << picture;
      break;
    }
    case kShow: {
      if (length != 4) return false;
      const uint16_t seq = uint16_t(data[2] | (data[3] << 8));
      if (picture >= kPictures || ((loaded_ >> picture) & 1u) == 0) {
        answer(kNotLoaded, seq, 0);
      } else {
        seq_ = seq;
        wanted_ = picture;
      }
      break;
    }
    case kPalette:
      if (length != 13) return false;
      for (uint8_t i = 0; i < 4; ++i) {
        // All LEDs may show the same colour, so its three parts together must fit the supply.
        const uint8_t* wanted = data + 1 + i * 3;
        const uint32_t sum = uint32_t(wanted[0]) + wanted[1] + wanted[2];
        for (uint8_t c = 0; c < 3; ++c) {
          palette_[i][c] = sum > level_ ? uint8_t(uint32_t(wanted[c]) * level_ / sum) : wanted[c];
        }
      }
      break;
    case kEnd:
      if (length != 1) return false;
      end();
      break;
    default:
      return false;
  }
  lastMessageMs_ = nowMs;
  return true;
}

bool Scan::takeAnswer(uint8_t* out) {
  if (!answerReady_.exchange(false)) return false;
  std::memcpy(out, answer_, kAnswerBytes);
  return true;
}

bool Scan::draw(uint8_t* rgb) {
  const int16_t picture = wanted_.exchange(-1);
  if (picture < 0) return false;
  const uint8_t* bits = pictures_[picture];
  for (uint16_t i = 0; i < leds_; ++i) {
    std::memcpy(rgb + size_t(i) * 3, palette_[(bits[i >> 2] >> ((i & 3) * 2)) & 3], 3);
  }
  return true;
}

void Scan::shown(uint32_t timeUs) {
  if (seq_ != 0) answer(kOk, seq_, timeUs);  // nobody asked for the darkness at the start
}

bool Scan::tick(uint32_t nowMs) {
  // The message may have arrived after the caller looked at the clock.
  if (active_ && int32_t(nowMs - lastMessageMs_) > int32_t(kSilenceMs)) end();
  return active_;
}

void Scan::answer(uint8_t status, uint16_t seq, uint32_t timeUs) {
  answer_[0] = kShown;
  answer_[1] = status;
  answer_[2] = uint8_t(seq);
  answer_[3] = uint8_t(seq >> 8);
  for (uint8_t i = 0; i < 4; ++i) answer_[4 + i] = uint8_t(timeUs >> (8 * i));
  answerReady_ = true;
}

}  // namespace tree
