#include "tree/noise.h"

#include "tree/color.h"

namespace tree {

// Integer mixing function: every input bit affects every output bit.
uint32_t hash32(uint32_t x) {
  x ^= x >> 16;
  x *= 0x7feb352dU;
  x ^= x >> 15;
  x *= 0x846ca68bU;
  x ^= x >> 16;
  return x;
}

float noise3(float x, float y, float z, uint32_t seed) {
  const int32_t ix = floorInt(x), iy = floorInt(y), iz = floorInt(z);
  const float tx = smoothstep(x - float(ix)), ty = smoothstep(y - float(iy)), tz = smoothstep(z - float(iz));
  const uint32_t pattern = hash32(seed + 0x9e3779b9U);  // once, not for each of the 8 corners
  const uint32_t x0 = uint32_t(ix) & 255u, x1 = uint32_t(ix + 1) & 255u;
  const uint32_t y0 = (uint32_t(iy) & 255u) << 8, y1 = (uint32_t(iy + 1) & 255u) << 8;
  const uint32_t z0 = (uint32_t(iz) & 255u) << 16, z1 = (uint32_t(iz + 1) & 255u) << 16;
  const auto corner = [pattern](uint32_t cell) { return float(int32_t(hash32(cell ^ pattern) >> 8)); };
  const auto face = [&](uint32_t zz) {
    const float a = corner(x0 | y0 | zz), b = corner(x1 | y0 | zz), c = corner(x0 | y1 | zz), d = corner(x1 | y1 | zz);
    const float top = a + (b - a) * tx, bottom = c + (d - c) * tx;
    return top + (bottom - top) * ty;
  };
  const float front = face(z0), back = face(z1);
  return (front + (back - front) * tz) * (1.0f / 16777216.0f);
}

}  // namespace tree
