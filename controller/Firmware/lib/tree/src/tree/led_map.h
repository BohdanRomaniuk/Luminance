#pragma once

#include <cstddef>
#include <cstdint>

namespace tree {

// The longest string on one data line. A picture for 600 LEDs takes 16.5 ms to send, so 50
// pictures a second are just possible.
constexpr uint16_t kMaxLeds = 600;

// What is known about the position of an LED.
enum LedFlag : uint8_t {
  kInterpolated = 1,   // not seen by the camera, placed between its neighbours on the string
  kDepthGuessed = 2,   // seen from one side only: height and side are right, the depth is assumed
  kUnknown = 4,        // no usable position: pictures and text leave this LED dark
  kOff = 8,            // broken or unwanted: always dark
  kByHand = 16,        // moved by hand on the map page
};

// Where one LED hangs, worked out once when the map is loaded. The unit is the height of the
// tree from its lowest to its highest LED; the trunk is at x = z = 0.
struct LedPos {
  float x = 0.0f;       // to the right, seen from the front
  float y = 0.0f;       // up: 0 at the lowest LED, 1 at the highest
  float z = 0.0f;       // towards the viewer in front of the tree
  float height = 0.0f;  // y, held between 0 and 1
  float turn = 0.0f;    // place round the trunk in turns: 0 in front, 0.25 on the right, always below 1
  float radius = 0.0f;  // distance from the trunk
  uint16_t index = 0;   // place on the string
  uint8_t flags = 0;    // LedFlag, any number of them
};

// The tree as a whole.
struct TreeShape {
  uint16_t leds = 0;
  float baseRadius = 0.3f;  // of the cone the LEDs hang on, at the bottom ...
  float topRadius = 0.02f;  // ... and at the top
  float spacing = 0.05f;    // typical distance from an LED to its nearest one: no detail can be finer
  uint8_t dims = 1;         // 1: guessed from the LED numbers, 2: seen from the front only, 3: from several sides
  uint16_t heightMm = 0;    // 0 if nobody has measured it

  float radiusAt(float y) const {
    const float h = y < 0.0f ? 0.0f : (y > 1.0f ? 1.0f : y);
    return baseRadius + (topRadius - baseRadius) * h;
  }
};

// The map as the app sends it and the controller stores it: a header of 32 bytes, then 8
// bytes for each LED. All numbers are little-endian, as in the memory of the ESP32.
struct MapHeader {
  char magic[4];        // "LMAP"
  uint8_t version;      // 1
  uint8_t recordSize;   // 8
  uint16_t leds;
  uint8_t dims;         // see TreeShape
  uint8_t reserved0;
  uint16_t heightMm;
  uint16_t baseRadius;  // in 1/16384 of the height of the tree, like every length in the file
  uint16_t topRadius;
  uint16_t spacing;
  uint16_t reserved1;
  uint32_t id;          // made up by the app for each new map: tells two maps apart
  uint32_t reserved2;
  uint32_t crc;         // CRC-32 of the 28 bytes before it and of all records
};
struct MapRecord {
  int16_t x, y, z;
  uint8_t quality;      // 0 to 100: how far the position can be trusted, for the map page
  uint8_t flags;
};
static_assert(sizeof(MapHeader) == 32 && sizeof(MapRecord) == 8, "the file must look the same everywhere");

constexpr float kMapUnit = 16384.0f;
constexpr size_t mapFileSize(uint16_t leds) { return sizeof(MapHeader) + size_t(leds) * sizeof(MapRecord); }
constexpr size_t kMaxMapFile = mapFileSize(kMaxLeds);

enum class MapError : uint8_t { None, TooShort, NotAMap, UnknownVersion, BadCount, BadLength, BadChecksum, BadShape };
const char* mapErrorText(MapError error);

// Continues a CRC-32 (the one used by zip and png) over more bytes; start with 0.
uint32_t crc32(uint32_t crc, const uint8_t* data, size_t length);

// The positions of all LEDs in the form the effects need.
class LedMap {
 public:
  // Without a scan: the string is assumed to wind evenly round a cone from the bottom to the
  // top, so effects over the height work at once and turning ones roughly.
  void guess(uint16_t leds, uint8_t windings);

  // Take over a stored or received file. If anything is wrong with it the map stays as it is.
  // LEDs beyond the end of the file (a string that was made longer) count as unknown.
  MapError load(const uint8_t* file, size_t length, uint16_t leds);

  uint16_t leds() const { return shape_.leds; }
  const TreeShape& shape() const { return shape_; }
  const LedPos& operator[](uint16_t led) const { return led_[led]; }
  const LedPos* begin() const { return led_; }
  const LedPos* end() const { return led_ + shape_.leds; }
  uint32_t id() const { return id_; }  // 0: guessed

 private:
  void place(uint16_t led, float x, float y, float z, uint8_t flags);

  LedPos led_[kMaxLeds];
  TreeShape shape_;
  uint32_t id_ = 0;
};

// Whether a file is a complete, undamaged map.
MapError checkMap(const uint8_t* file, size_t length);

}  // namespace tree
