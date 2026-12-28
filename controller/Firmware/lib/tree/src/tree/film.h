#pragma once

#include <cstddef>
#include <cstdint>

#include "tree/color.h"

namespace tree {

// A picture of the user's own, still or moving: a small raster with up to 255 colours that is laid
// on the tree like the built-in pictures. It knows nothing of the LEDs, so it stays right when the
// tree is scanned again, and fits every tree.
//
// The file as the app sends it and the controller stores it; all numbers little-endian:
//   header of 16 bytes;
//   `colors` times 3 bytes: red, green, blue as the LEDs get them;
//   `frames` times 2 bytes: how long each picture is shown, in milliseconds;
//   `frames` times width * height bytes: the points, row by row from the top left. 0 is the ground
//   of the effect, 1 the first colour.
struct FilmHeader {
  char magic[4];     // "LFLM"
  uint8_t version;   // 1
  uint8_t width;     // in points
  uint8_t height;
  uint8_t colors;
  uint16_t frames;
  uint16_t reserved;
  uint32_t crc;      // CRC-32 of the 12 bytes before it and of all that follows; also tells two films apart
};
static_assert(sizeof(FilmHeader) == 16, "the file must look the same everywhere");

constexpr uint8_t kMaxFilmSide = 32;             // finer than any string of 600 LEDs can show
constexpr uint16_t kMaxFilmFrames = 1000;
constexpr uint16_t kMinFilmFrameMs = 10;
constexpr size_t kMaxFilmFile = 32 * 1024;       // it is in memory as a whole while it is shown
constexpr uint8_t kFilmSlots = 16;               // places for films in the controller

enum class FilmError : uint8_t { None, TooShort, NotAFilm, UnknownVersion, BadSize, BadLength, BadChecksum, BadTimes, BadPoints };
const char* filmErrorText(FilmError error);

// Finds out whether a film is complete and undamaged, piece by piece, so that it can be stored without
// ever being in memory as a whole.
class FilmCheck {
 public:
  void add(const uint8_t* piece, size_t length);
  FilmError result() const;  // when everything has been added

 private:
  void readHeader();

  FilmHeader header_{};
  size_t length_ = 0, times_ = 0, points_ = 0, end_ = 0;  // times, points and end: where they are in the file
  uint32_t crc_ = 0;
  uint8_t lowByte_ = 0;
  FilmError headerError_ = FilmError::None, contentError_ = FilmError::None;
};

// The same for a file that is in memory.
FilmError checkFilm(const uint8_t* file, size_t length);

// Looks into the bytes of a file, which must stay where they are as long as the film is in use.
class Film {
 public:
  Film() = default;                  // has no pictures: everything is ground
  explicit Film(const uint8_t* file);  // must have passed checkFilm()

  uint16_t frames() const { return frames_; }
  uint8_t width() const { return width_; }
  uint8_t height() const { return height_; }

  // What is shown at a moment of the effect clock: one picture turning into the next. The last part
  // of the time of a picture, `soft` from 0 to 1, is used for that.
  struct Moment {
    uint16_t now = 0, next = 0;
    float share = 0.0f;  // of the next one
  };
  Moment at(float t, float soft) const;

  // Colour of a point; `ground` for the ones that belong to it and all outside the picture.
  Color point(uint16_t frame, int32_t column, int32_t row, Color ground) const {
    if (column < 0 || column >= width_ || row < 0 || row >= height_ || frame >= frames_) return ground;
    const uint8_t number = points_[(size_t(frame) * height_ + size_t(row)) * width_ + size_t(column)];
    if (number == 0) return ground;
    const uint8_t* color = colors_ + size_t(number - 1) * 3;
    return {float(color[0]), float(color[1]), float(color[2])};
  }

 private:
  uint16_t timeOf(uint16_t frame) const { return uint16_t(times_[frame * 2] | (times_[frame * 2 + 1] << 8)); }

  uint16_t frames_ = 0;
  uint8_t width_ = 0, height_ = 0;
  uint32_t durationMs_ = 0;
  const uint8_t *colors_ = nullptr, *times_ = nullptr, *points_ = nullptr;
};

// An example, shown in a place where the user has stored nothing: a snowman, who lifts his hat.
extern const uint8_t kSampleFilm[];
extern const size_t kSampleFilmSize;

}  // namespace tree
