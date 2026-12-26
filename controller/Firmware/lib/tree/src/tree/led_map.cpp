#include "tree/led_map.h"

#include <cmath>
#include <cstring>

#include "tree/color.h"

namespace tree {

namespace {

constexpr float kTau = 6.28318530718f;

MapHeader readHeader(const uint8_t* file) {
  MapHeader header;
  std::memcpy(&header, file, sizeof header);
  return header;
}

}  // namespace

const char* mapErrorText(MapError error) {
  switch (error) {
    case MapError::None:           return "";
    case MapError::TooShort:       return "The map is cut off.";
    case MapError::NotAMap:        return "This is not a Luminance map.";
    case MapError::UnknownVersion: return "The map comes from a newer app. Update the controller.";
    case MapError::BadCount:       return "The map has no LEDs or too many.";
    case MapError::BadLength:      return "The map does not have the length it claims.";
    case MapError::BadChecksum:    return "The map was damaged on the way.";
    case MapError::BadShape:       return "The map describes an impossible tree.";
  }
  return "";
}

uint32_t crc32(uint32_t crc, const uint8_t* data, size_t length) {
  // Four bits at a time: 64 bytes of table instead of 1 KB, and fast enough for a map.
  static const uint32_t kTable[16] = {0x00000000, 0x1db71064, 0x3b6e20c8, 0x26d930ac, 0x76dc4190, 0x6b6b51f4,
                                      0x4db26158, 0x5005713c, 0xedb88320, 0xf00f9344, 0xd6d6a3e8, 0xcb61b38c,
                                      0x9b64c2b0, 0x86d3d2d4, 0xa00ae278, 0xbdbdf21c};
  crc = ~crc;
  for (size_t i = 0; i < length; ++i) {
    crc ^= data[i];
    crc = (crc >> 4) ^ kTable[crc & 15];
    crc = (crc >> 4) ^ kTable[crc & 15];
  }
  return ~crc;
}

MapError checkMap(const uint8_t* file, size_t length) {
  if (length < sizeof(MapHeader)) return MapError::TooShort;
  const MapHeader header = readHeader(file);
  if (std::memcmp(header.magic, "LMAP", 4) != 0) return MapError::NotAMap;
  if (header.version != 1 || header.recordSize != sizeof(MapRecord)) return MapError::UnknownVersion;
  if (header.leds == 0 || header.leds > kMaxLeds) return MapError::BadCount;
  if (length != mapFileSize(header.leds)) return MapError::BadLength;
  uint32_t crc = crc32(0, file, offsetof(MapHeader, crc));
  crc = crc32(crc, file + sizeof(MapHeader), length - sizeof(MapHeader));
  if (crc != header.crc) return MapError::BadChecksum;
  if (header.dims < 1 || header.dims > 3 || header.baseRadius == 0) return MapError::BadShape;
  return MapError::None;
}

void LedMap::place(uint16_t led, float x, float y, float z, uint8_t flags) {
  LedPos& pos = led_[led];
  pos.x = x;
  pos.y = y;
  pos.z = z;
  pos.height = clamp01(y);
  pos.radius = std::sqrt(x * x + z * z);
  float turn = pos.radius > 0.0f ? std::atan2(x, z) / kTau : 0.0f;
  if (turn < 0.0f) turn += 1.0f;
  pos.turn = turn < 1.0f ? turn : 0.0f;
  pos.index = led;
  pos.flags = flags;
}

void LedMap::guess(uint16_t leds, uint8_t windings) {
  if (leds > kMaxLeds) leds = kMaxLeds;
  shape_ = TreeShape();
  shape_.leds = leds;
  shape_.dims = 1;
  id_ = 0;

  // An even winding uses more string near the bottom, where the way round is longer. With
  // the radius falling from r0 to r1, the share s of the string is used up at the height
  // where r0 h - (r0 - r1) h^2 / 2 has reached s (r0 + r1) / 2.
  const float r0 = shape_.baseRadius, r1 = shape_.topRadius, slope = r0 - r1;
  for (uint16_t i = 0; i < leds; ++i) {
    const float share = leds > 1 ? float(i) / float(leds - 1) : 0.0f;
    const float root = r0 * r0 - slope * share * (r0 + r1);
    const float h = clamp01((r0 - std::sqrt(root > 0.0f ? root : 0.0f)) / slope);
    const float angle = kTau * float(windings) * h, radius = shape_.radiusAt(h);
    place(i, radius * std::sin(angle), h, radius * std::cos(angle), kInterpolated);
  }
  // The area of the cone shared out among the LEDs.
  const float area = 0.5f * kTau * (r0 + r1);
  shape_.spacing = leds > 0 ? std::sqrt(area / float(leds)) : 0.05f;
}

MapError LedMap::load(const uint8_t* file, size_t length, uint16_t leds) {
  const MapError error = checkMap(file, length);
  if (error != MapError::None) return error;
  const MapHeader header = readHeader(file);
  if (leds > kMaxLeds) leds = kMaxLeds;

  shape_.leds = leds;
  shape_.dims = header.dims;
  shape_.heightMm = header.heightMm;
  shape_.baseRadius = float(header.baseRadius) / kMapUnit;
  shape_.topRadius = float(header.topRadius) / kMapUnit;
  shape_.spacing = header.spacing > 0 ? float(header.spacing) / kMapUnit : 0.05f;
  id_ = header.id != 0 ? header.id : 1;

  for (uint16_t i = 0; i < leds; ++i) {
    if (i >= header.leds) {
      place(i, 0.0f, 0.0f, 0.0f, kUnknown);
      continue;
    }
    MapRecord record;
    std::memcpy(&record, file + sizeof(MapHeader) + size_t(i) * sizeof record, sizeof record);
    place(i, float(record.x) / kMapUnit, float(record.y) / kMapUnit, float(record.z) / kMapUnit, record.flags);
  }
  return MapError::None;
}

}  // namespace tree
