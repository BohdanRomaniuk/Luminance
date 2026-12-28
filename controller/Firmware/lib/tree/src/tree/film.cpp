#pragma GCC optimize("O2")  // the ESP32 build asks for small code everywhere else

#include "tree/film.h"

#include <cstring>

#include "tree/effects.h"
#include "tree/led_map.h"
#include "tree/noise.h"

namespace tree {

const char* filmErrorText(FilmError error) {
  switch (error) {
    case FilmError::None:           return "";
    case FilmError::TooShort:       return "The picture is cut off.";
    case FilmError::NotAFilm:       return "This is not a Luminance picture.";
    case FilmError::UnknownVersion: return "The picture comes from a newer app. Update the controller.";
    case FilmError::BadSize:        return "The picture is empty or too large.";
    case FilmError::BadLength:      return "The picture does not have the length it claims.";
    case FilmError::BadChecksum:    return "The picture was damaged on the way.";
    case FilmError::BadTimes:       return "A part of the film is too short.";
    case FilmError::BadPoints:      return "The picture uses a colour it does not have.";
  }
  return "";
}

void FilmCheck::readHeader() {
  const FilmHeader& h = header_;
  if (std::memcmp(h.magic, "LFLM", 4) != 0) {
    headerError_ = FilmError::NotAFilm;
  } else if (h.version != 1) {
    headerError_ = FilmError::UnknownVersion;
  } else if (h.width == 0 || h.width > kMaxFilmSide || h.height == 0 || h.height > kMaxFilmSide || h.frames == 0 ||
             h.frames > kMaxFilmFrames) {
    headerError_ = FilmError::BadSize;
  } else {
    times_ = sizeof h + size_t(h.colors) * 3;
    points_ = times_ + size_t(h.frames) * 2;
    end_ = points_ + size_t(h.frames) * h.width * h.height;
    if (end_ > kMaxFilmFile) headerError_ = FilmError::BadSize;
  }
  crc_ = crc32(0, reinterpret_cast<const uint8_t*>(&header_), offsetof(FilmHeader, crc));
}

void FilmCheck::add(const uint8_t* piece, size_t length) {
  for (; length > 0 && length_ < sizeof header_; ++piece, --length) {
    reinterpret_cast<uint8_t*>(&header_)[length_] = *piece;
    if (++length_ == sizeof header_) readHeader();
  }
  if (headerError_ != FilmError::None || length_ + length > end_) {
    length_ += length;
    return;
  }
  crc_ = crc32(crc_, piece, length);
  for (; length > 0; ++piece, --length, ++length_) {
    if (length_ >= points_) {
      if (*piece > header_.colors) contentError_ = FilmError::BadPoints;
    } else if (length_ >= times_) {
      if ((length_ - times_) % 2 == 0) lowByte_ = *piece;
      else if ((lowByte_ | (*piece << 8)) < kMinFilmFrameMs) contentError_ = FilmError::BadTimes;
    }
  }
}

FilmError FilmCheck::result() const {
  if (length_ < sizeof header_) return FilmError::TooShort;
  if (headerError_ != FilmError::None) return headerError_;
  if (length_ != end_) return FilmError::BadLength;
  return crc_ != header_.crc ? FilmError::BadChecksum : contentError_;
}

FilmError checkFilm(const uint8_t* file, size_t length) {
  FilmCheck check;
  check.add(file, length);
  return check.result();
}

Film::Film(const uint8_t* file) {
  FilmHeader header;
  std::memcpy(&header, file, sizeof header);
  frames_ = header.frames;
  width_ = header.width;
  height_ = header.height;
  colors_ = file + sizeof header;
  times_ = colors_ + size_t(header.colors) * 3;
  points_ = times_ + size_t(header.frames) * 2;
  for (uint16_t i = 0; i < frames_; ++i) durationMs_ += timeOf(i);
}

Film::Moment Film::at(float t, float soft) const {
  Moment moment;
  if (frames_ < 2) return moment;
  // The film runs a whole number of times in one turn of the effect clock, so that nothing jumps
  // when that starts again. Its speed changes a little for that, by 0.1 % if it lasts ten seconds.
  constexpr float kWrapS = float(kEffectClockWrapS);
  const float runs = float(floorInt(kWrapS * 1000.0f / float(durationMs_) + 0.5f));
  float passed = wrap01(t * ((runs < 1.0f ? 1.0f : runs) / kWrapS)) * float(durationMs_);
  uint16_t now = 0;
  while (now + 1 < frames_ && passed >= float(timeOf(now))) passed -= float(timeOf(now++));
  const float rest = float(timeOf(now)) - passed, change = soft * float(timeOf(now));
  moment.now = now;
  moment.next = uint16_t((now + 1) % frames_);
  if (rest < change) moment.share = smoothstep(1.0f - rest / change);
  return moment;
}

}  // namespace tree
