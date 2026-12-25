#pragma once

namespace tree {

// Drive level of one LED, 0..255 per channel. Kept as float until the very last step so
// that fades and slow effects are not limited to the 256 levels the string accepts.
struct Color {
  float r;
  float g;
  float b;
};

inline Color scale(Color c, float k) { return {c.r * k, c.g * k, c.b * k}; }

inline float mix(float a, float b, float t) { return a + (b - a) * t; }

inline Color mix(Color a, Color b, float t) {
  return {a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t};
}

inline float clamp01(float v) { return v < 0.0f ? 0.0f : (v > 1.0f ? 1.0f : v); }

// 0 below 0, 1 above 1, and an S-shaped curve with no sudden start or stop in between.
inline float smoothstep(float v) {
  v = clamp01(v);
  return v * v * (3.0f - 2.0f * v);
}

// Both colours together, held at what an LED can show.
inline Color add(Color a, Color b) {
  const Color sum{a.r + b.r, a.g + b.g, a.b + b.b};
  return {sum.r < 255.0f ? sum.r : 255.0f, sum.g < 255.0f ? sum.g : 255.0f, sum.b < 255.0f ? sum.b : 255.0f};
}

// 0xRRGGBB, the way colours are stored as settings and sent by the app.
inline Color fromHex(int rgb) {
  return {float((rgb >> 16) & 255), float((rgb >> 8) & 255), float(rgb & 255)};
}

}  // namespace tree
