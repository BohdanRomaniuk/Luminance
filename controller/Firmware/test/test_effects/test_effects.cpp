// The effects: no value outside 0..255, no seam at the back of the tree, no jump when the clock
// starts again, calm movement, and the same colours as the preview of the app.
//
// The last of these is checked against shared/effects.txt, which the tests of the app read
// too. After a wanted change of an effect write the file anew:
//     LUMINANCE_WRITE_GOLDEN=1 python build.py --test
// change client/src/Luminance.Core/Effects in the same way, and look at the difference in git.

#include <unity.h>

#include <algorithm>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>
#include <vector>

#include "tree/effects.h"
#include "tree/noise.h"

using namespace tree;

namespace {

LedMap map;
Scene scene;

// A cone of 200 LEDs, evenly spread, good from all sides.
std::vector<uint8_t> coneFile(uint16_t leds, uint8_t dims, uint8_t flags = 0) {
  std::vector<uint8_t> file(mapFileSize(leds));
  MapHeader header{};
  std::memcpy(header.magic, "LMAP", 4);
  header.version = 1;
  header.recordSize = sizeof(MapRecord);
  header.leds = leds;
  header.dims = dims;
  header.baseRadius = 5243;  // 0.32
  header.topRadius = 492;    // 0.03
  header.spacing = uint16_t(16384.0f * std::sqrt(1.1f / float(leds)));
  header.id = 5;
  for (uint16_t i = 0; i < leds; ++i) {
    const float h = 1.0f - std::sqrt(1.0f - float(i) / float(leds - 1) * 0.999f), angle = 2.39996f * float(i);
    const float r = 0.32f - 0.29f * h;
    const MapRecord record{int16_t(std::lround(r * std::sin(angle) * 16384.0f)), int16_t(std::lround(h * 16384.0f / 0.96838f)),
                           int16_t(std::lround(r * std::cos(angle) * 16384.0f)), 100,
                           uint8_t(i % 37 == 5 ? uint8_t(kInterpolated) : i % 61 == 7 ? uint8_t(kUnknown) : flags)};
    std::memcpy(file.data() + sizeof header + i * sizeof record, &record, sizeof record);
  }
  const uint32_t crc = crc32(0, reinterpret_cast<const uint8_t*>(&header), offsetof(MapHeader, crc));
  header.crc = crc32(crc, file.data() + sizeof header, leds * sizeof(MapRecord));
  std::memcpy(file.data(), &header, sizeof header);
  return file;
}

void useCone(uint16_t leds = 200, uint8_t dims = 3) {
  const auto file = coneFile(leds, dims);
  TEST_ASSERT_TRUE(map.load(file.data(), file.size(), leds) == MapError::None);
}

const Film sampleFilm(kSampleFilm);

FrameInfo frameAt(float t, const ParamValues& params, uint32_t seed = 3) {
  FrameInfo frame;
  frame.t = t;
  frame.seed = seed;
  frame.map = &map;
  frame.param = params.value;
  frame.text = "Різдво ♥ 2027!";
  frame.film = &sampleFilm;
  return frame;
}

// Every parameter at its lowest, middle and highest value, one after the other; of a choice every word.
std::vector<ParamValues> variants(EffectId id) {
  const EffectInfo& info = effectInfo(id);
  std::vector<ParamValues> all{initialParams(id)};
  for (uint8_t p = 0; p < info.paramCount; ++p) {
    const ParamInfo& param = info.params[p];
    const int32_t step = param.kind == ParamKind::Choice ? 1 : std::max(1, (param.highest - param.lowest) / 2);
    for (int32_t value = param.lowest; value <= param.highest; value += step) {
      ParamValues v = initialParams(id);
      v.value[p] = value;
      all.push_back(v);
    }
    all.back().value[p] = param.highest;
  }
  return all;
}

bool usable(Color c) {
  for (const float v : {c.r, c.g, c.b}) {
    if (!(v >= -0.001f && v <= 255.001f)) return false;  // also catches "not a number"
  }
  return true;
}

void test_colours_stay_in_range() {
  for (const uint8_t dims : {uint8_t(3), uint8_t(2), uint8_t(0)}) {
    if (dims == 0) map.guess(200, 10); else useCone(200, dims);
    for (uint8_t i = 0; i < kEffectCount; ++i) {
      const EffectId id = EffectId(i);
      for (const ParamValues& params : variants(id)) {
        for (const float t : {0.0f, 0.37f, 5.21f, 100.9f, 2047.3f, 4095.99f}) {
          const FrameInfo frame = frameAt(t, params);
          prepareScene(id, frame, scene);
          for (const LedPos& led : map) {
            if (!usable(effectColor(id, frame, scene, led))) TEST_FAIL_MESSAGE(effectInfo(id).key);
          }
        }
      }
    }
  }
}

void test_a_single_led_is_enough() {
  map.guess(1, 10);
  for (uint8_t i = 0; i < kEffectCount; ++i) {
    const ParamValues params = initialParams(EffectId(i));
    const FrameInfo frame = frameAt(1.0f, params);
    prepareScene(EffectId(i), frame, scene);
    TEST_ASSERT_TRUE(usable(effectColor(EffectId(i), frame, scene, map[0])));
  }
}

float difference(Color a, Color b) {
  return std::max({std::fabs(a.r - b.r), std::fabs(a.g - b.g), std::fabs(a.b - b.b)});
}

// Two LEDs next to each other behind the tree, one a hair to the left, the other to the right.
void test_no_seam_at_the_back() {
  useCone();
  for (uint8_t i = 0; i < kEffectCount; ++i) {
    const EffectId id = EffectId(i);
    if (id == EffectId::Picture || id == EffectId::Text || id == EffectId::Film) continue;  // two pictures meet at the sides
    if (id == EffectId::MeteorShower || id == EffectId::Twinkle || id == EffectId::Glitter) continue;  // columns and single LEDs
    for (const ParamValues& params : variants(id)) {
      if (id == EffectId::ColorWipe && params.value[2] == 3) continue;  // starts at the back on purpose
      for (const float t : {0.4f, 3.3f, 77.7f}) {
        const FrameInfo frame = frameAt(t, params);
        prepareScene(id, frame, scene);
        for (const float y : {0.1f, 0.35f, 0.62f, 0.9f}) {
          LedPos left, right;
          left.y = right.y = left.height = right.height = y;
          left.radius = right.radius = map.shape().radiusAt(y);
          left.z = right.z = -left.radius;
          left.x = -0.0001f;
          right.x = 0.0001f;
          left.turn = 0.5f + 0.0001f / (6.2832f * left.radius);
          right.turn = 0.5f - 0.0001f / (6.2832f * left.radius);
          left.index = right.index = 10;
          const float jump = difference(effectColor(id, frame, scene, left), effectColor(id, frame, scene, right));
          TEST_ASSERT_TRUE_MESSAGE(jump < 6.0f, effectInfo(id).key);
        }
      }
    }
  }
}

void test_no_jump_when_the_clock_starts_again() {
  useCone();
  for (uint8_t i = 0; i < kEffectCount; ++i) {
    const EffectId id = EffectId(i);
    if (id == EffectId::Text) continue;  // may start its text again
    for (const ParamValues& params : variants(id)) {
      if (id == EffectId::Film && params.value[5] == 0) continue;  // a film without softness has hard cuts
      static Scene before, after;
      const FrameInfo last = frameAt(4095.9995f, params), first = frameAt(0.0f, params);
      prepareScene(id, last, before);
      prepareScene(id, first, after);
      int jumps = 0;
      for (const LedPos& led : map) {
        const float jump = difference(effectColor(id, last, before, led), effectColor(id, first, after, led));
        if (jump > 14.0f) ++jumps;
      }
      // An LED or two may just be crossed by the sharp edge of a stripe.
      TEST_ASSERT_TRUE_MESSAGE(jumps <= 2, effectInfo(id).key);
    }
  }
}

// The LED at a place of the cone.
LedPos ledAt(float turn, float y) {
  LedPos led;
  led.y = led.height = y;
  led.turn = turn - std::floor(turn);
  led.radius = map.shape().radiusAt(y);
  led.x = led.radius * std::sin(6.2831853f * led.turn);
  led.z = led.radius * std::cos(6.2831853f * led.turn);
  return led;
}

// Only the first picture of the example: the snowman stands still.
std::vector<uint8_t> stillFilm() {
  FilmHeader header;
  std::memcpy(&header, kSampleFilm, sizeof header);
  const size_t before = sizeof header + size_t(header.colors) * 3 + 2;
  std::vector<uint8_t> file(kSampleFilm, kSampleFilm + before);
  const uint8_t* points = kSampleFilm + before + size_t(header.frames - 1) * 2;
  file.insert(file.end(), points, points + size_t(header.width) * header.height);
  header.frames = 1;
  std::memcpy(file.data(), &header, sizeof header);
  return file;
}

// "All sides": whoever stands a quarter of the way round the tree sees a picture 4 seconds later, and a text one
// run later, exactly as those in front of it have seen it.
void test_every_side_sees_the_same() {
  useCone();
  const auto file = stillFilm();
  const Film still(file.data());
  for (const EffectId id : {EffectId::Picture, EffectId::Text, EffectId::Film}) {
    const EffectInfo& info = effectInfo(id);
    ParamValues params = initialParams(id);
    TEST_ASSERT_EQUAL_STRING("sides", info.params[info.paramCount - 1].key);
    params.value[info.paramCount - 1] = info.params[info.paramCount - 1].highest;
    int lit = 0;
    for (const float t : {1.1f, 3.7f, 6.2f}) {
      FrameInfo first = frameAt(t, params);
      first.film = &still;
      static Scene inFront, atTheSide;
      prepareScene(id, first, inFront);
      FrameInfo then = frameAt(t + (id == EffectId::Text ? inFront.k[2] / 6.0f : 4.0f), params);
      then.film = &still;
      prepareScene(id, then, atTheSide);
      for (int i = 0; i < 400; ++i) {
        const float turn = 0.0025f * float(i) + 0.0007f, y = 0.05f + 0.0013f * float(i % 331);
        const Color a = effectColor(id, first, inFront, ledAt(turn, y)), b = effectColor(id, then, atTheSide, ledAt(turn + 0.25f, y));
        TEST_ASSERT_TRUE_MESSAGE(difference(a, b) < 3.0f, info.key);
        if (a.r > 200.0f) ++lit;
      }
    }
    TEST_ASSERT_TRUE_MESSAGE(lit > 100, info.key);
  }
}

void test_no_flicker() {
  // From one picture to the next (20 ms) an LED changes gently, except where an effect is made of sparks and in a
  // film, which is as fast as its author has made it.
  useCone();
  for (uint8_t i = 0; i < kEffectCount; ++i) {
    const EffectId id = EffectId(i);
    const float most = id == EffectId::Glitter || id == EffectId::Fireworks || id == EffectId::Ripples ||
                       id == EffectId::MeteorShower || id == EffectId::Lighthouse || id == EffectId::Film ? 256.0f : 80.0f;
    const ParamValues params = initialParams(id);
    std::vector<Color> before;
    for (int step = 0; step < 1000; ++step) {
      const FrameInfo frame = frameAt(30.0f + float(step) * 0.02f, params);
      prepareScene(id, frame, scene);
      for (const LedPos& led : map) {
        const Color color = effectColor(id, frame, scene, led);
        if (step > 0 && difference(color, before[led.index]) > most) TEST_FAIL_MESSAGE(effectInfo(id).key);
        if (step == 0) before.push_back(color); else before[led.index] = color;
      }
    }
  }
}

void test_test_band_covers_every_led() {
  useCone();
  std::vector<float> rising(map.leds()), turning(map.leds());
  for (float t = 0.0f; t < kBandS; t += 0.02f) {
    for (const LedPos& led : map) {
      float& most = t < 5.0f ? rising[led.index] : turning[led.index];
      most = std::max(most, testBand(t, map.shape(), led).r);
    }
  }
  for (const LedPos& led : map) {
    if ((led.flags & kUnknown) != 0) continue;
    TEST_ASSERT_TRUE(rising[led.index] > 230.0f);
    TEST_ASSERT_TRUE(turning[led.index] > 230.0f);
  }
}

void test_font() {
  const char* text = "Їж♥";
  TEST_ASSERT_EQUAL_HEX32(0x0407, nextCharacter(text));
  TEST_ASSERT_EQUAL_HEX32(0x0436, nextCharacter(text));
  TEST_ASSERT_EQUAL_HEX32(0x2665, nextCharacter(text));
  TEST_ASSERT_EQUAL_HEX32(0, nextCharacter(text));
  const char* damaged = "\xD0" "A\xFF";
  TEST_ASSERT_EQUAL_HEX32(0xFFFD, nextCharacter(damaged));
  TEST_ASSERT_EQUAL_HEX32('A', nextCharacter(damaged));
  TEST_ASSERT_EQUAL_HEX32(0xFFFD, nextCharacter(damaged));
  TEST_ASSERT_EQUAL_PTR(glyph(0x0416), glyph(0x0436));  // small letters as capitals
  TEST_ASSERT_EQUAL_PTR(glyph(0x0407), glyph(0x0457));
  TEST_ASSERT_EQUAL_PTR(glyph(0x0490), glyph(0x0491));
  TEST_ASSERT_EQUAL_PTR(glyph('A'), glyph('a'));
  TEST_ASSERT_EQUAL_PTR(glyph('?'), glyph(0x4E2D));
  // Every letter of the Ukrainian alphabet has a picture of its own.
  const char* alphabet = "АБВГҐДЕЄЖЗИІЇЙКЛМНОПРСТУФХЦЧШЩЬЮЯабвгґдеєжзиіїйклмнопрстуфхцчшщьюя";
  for (uint32_t c = nextCharacter(alphabet); c != 0; c = nextCharacter(alphabet)) {
    TEST_ASSERT_TRUE(glyph(c) != glyph('?'));
  }
  uint8_t columns[12];
  TEST_ASSERT_EQUAL_UINT32(12, textColumns("ABC", columns, sizeof columns));
}

// ---- the file both sides are compared with

std::string goldenPath() {
  const std::string here = __FILE__;
  const size_t end = here.rfind("controller");
  return (end == std::string::npos ? std::string("../../") : here.substr(0, end)) + "shared/effects.txt";
}

// One line per picture: effect, clock, seed, parameters, then the colours of every 9th LED.
std::vector<std::string> goldenLines() {
  std::vector<std::string> lines;
  char part[64];
  useCone(180);
  for (uint8_t i = 0; i < kEffectCount; ++i) {
    const EffectId id = EffectId(i);
    const EffectInfo& info = effectInfo(id);
    std::vector<ParamValues> sets{initialParams(id)};
    for (int kind = 0; kind < 2; ++kind) {  // two more, with every parameter moved
      ParamValues v;
      for (uint8_t p = 0; p < info.paramCount; ++p) {
        const ParamInfo& param = info.params[p];
        const uint32_t range = uint32_t(param.highest - param.lowest) + 1u;
        v.value[p] = param.lowest + int32_t(hash32(uint32_t(i * 64 + kind * 16 + p + 1)) % range);
      }
      sets.push_back(v);
    }
    for (uint8_t p = 0; p < info.paramCount; ++p) {  // and one for every other word of a choice
      if (info.params[p].kind != ParamKind::Choice) continue;
      for (int32_t word = info.params[p].lowest; word <= info.params[p].highest; ++word) {
        if (word == info.params[p].initial) continue;
        sets.push_back(sets[0]);
        sets.back().value[p] = word;
      }
    }
    for (size_t set = 0; set < sets.size(); ++set) {
      for (const float t : {0.3f, 17.77f, 3001.4f}) {
        const FrameInfo frame = frameAt(t, sets[set], uint32_t(set * 1000 + 3));
        prepareScene(id, frame, scene);
        std::snprintf(part, sizeof part, "%s %.2f %u ", info.key, double(t), unsigned(frame.seed));
        std::string line = part;
        for (uint8_t p = 0; p < info.paramCount; ++p) line += (p > 0 ? "," : "") + std::to_string(sets[set].value[p]);
        line += " :";
        for (uint16_t led = 0; led < map.leds(); led += 9) {
          const Color c = effectColor(id, frame, scene, map[led]);
          std::snprintf(part, sizeof part, " %.2f,%.2f,%.2f", double(c.r), double(c.g), double(c.b));
          line += part;
        }
        lines.push_back(line);
      }
    }
  }
  for (const float t : {0.5f, 2.6f, 4.4f, 6.1f, 7.5f, 9.2f}) {
    std::snprintf(part, sizeof part, "band %.2f 0  :", double(t));
    std::string line = part;
    for (uint16_t led = 0; led < map.leds(); led += 9) {
      const Color c = testBand(t, map.shape(), map[led]);
      std::snprintf(part, sizeof part, " %.2f,%.2f,%.2f", double(c.r), double(c.g), double(c.b));
      line += part;
    }
    lines.push_back(line);
  }
  return lines;
}

void test_same_colours_as_the_app() {
  const std::vector<std::string> lines = goldenLines();
  const std::string path = goldenPath();
  if (std::getenv("LUMINANCE_WRITE_GOLDEN") != nullptr) {
    FILE* file = std::fopen(path.c_str(), "w");
    TEST_ASSERT_NOT_NULL_MESSAGE(file, path.c_str());
    std::fprintf(file, "# Colours of the effects on a cone of 180 LEDs, written by controller/Firmware/test/test_effects.\n"
                       "# effect, clock, seed, parameters : red,green,blue of every 9th LED\n");
    for (const std::string& line : lines) std::fprintf(file, "%s\n", line.c_str());
    std::fclose(file);
    // ... and the map it belongs to, as the app would send it.
    file = std::fopen((path.substr(0, path.size() - 4) + ".lmap").c_str(), "wb");
    TEST_ASSERT_NOT_NULL(file);
    const auto cone = coneFile(180, 3);
    std::fwrite(cone.data(), 1, cone.size(), file);
    std::fclose(file);
    return;
  }

  FILE* file = std::fopen(path.c_str(), "r");
  TEST_ASSERT_NOT_NULL_MESSAGE(file, path.c_str());
  static char stored[8192];
  size_t at = 0;
  while (std::fgets(stored, sizeof stored, file) != nullptr) {
    if (stored[0] == '#') continue;
    TEST_ASSERT_TRUE(at < lines.size());
    const char* wanted = std::strchr(stored, ':');
    const char* found = std::strchr(lines[at].c_str(), ':');
    TEST_ASSERT_EQUAL_STRING_LEN(stored, lines[at].c_str(), size_t(found - lines[at].c_str()));
    char* end = nullptr;
    const char *a = wanted + 1, *b = found + 1;
    for (int number = 0;; ++number) {
      const float x = std::strtof(a, &end);
      if (end == a) break;
      a = *end == ',' ? end + 1 : end;
      const float y = std::strtof(b, &end);
      b = *end == ',' ? end + 1 : end;
      if (std::fabs(x - y) > 0.1f) {
        static char message[160];
        std::snprintf(message, sizeof message, "%.60s number %d: %.2f instead of %.2f", stored, number, double(y), double(x));
        TEST_FAIL_MESSAGE(message);
      }
    }
    ++at;
  }
  std::fclose(file);
  TEST_ASSERT_EQUAL_UINT32(lines.size(), at);
}

}  // namespace

void setUp() {}
void tearDown() {}

int main() {
  UNITY_BEGIN();
  RUN_TEST(test_colours_stay_in_range);
  RUN_TEST(test_a_single_led_is_enough);
  RUN_TEST(test_no_seam_at_the_back);
  RUN_TEST(test_no_jump_when_the_clock_starts_again);
  RUN_TEST(test_every_side_sees_the_same);
  RUN_TEST(test_no_flicker);
  RUN_TEST(test_test_band_covers_every_led);
  RUN_TEST(test_font);
  RUN_TEST(test_same_colours_as_the_app);
  return UNITY_END();
}
