// The map of the tree: reading the file of the app, refusing damaged ones, and the guess that
// is used before the first scan.

#include <unity.h>

#include <cmath>
#include <cstring>
#include <vector>

#include "tree/led_map.h"

using namespace tree;

namespace {

LedMap map;

std::vector<uint8_t> makeFile(const std::vector<MapRecord>& records, uint8_t dims = 3) {
  MapHeader header{};
  std::memcpy(header.magic, "LMAP", 4);
  header.version = 1;
  header.recordSize = sizeof(MapRecord);
  header.leds = uint16_t(records.size());
  header.dims = dims;
  header.heightMm = 1800;
  header.baseRadius = 4915;  // 0.3
  header.topRadius = 328;    // 0.02
  header.spacing = 819;      // 0.05
  header.id = 77;
  std::vector<uint8_t> file(mapFileSize(header.leds));
  std::memcpy(file.data() + sizeof header, records.data(), records.size() * sizeof(MapRecord));
  uint32_t crc = crc32(0, reinterpret_cast<const uint8_t*>(&header), offsetof(MapHeader, crc));
  header.crc = crc32(crc, file.data() + sizeof header, records.size() * sizeof(MapRecord));
  std::memcpy(file.data(), &header, sizeof header);
  return file;
}

const std::vector<MapRecord> kFour = {
    {0, 0, 4915, 100, 0},                    // in front, at the bottom
    {4096, 4096, 0, 90, 0},                  // on the right
    {0, 8192, -4096, 50, kInterpolated},     // at the back
    {-2048, 16384, 0, 10, kDepthGuessed}};   // on the left, at the top

void test_checksum_is_the_common_one() {
  const uint8_t text[] = "123456789";
  TEST_ASSERT_EQUAL_HEX32(0xCBF43926, crc32(0, text, 9));
  TEST_ASSERT_EQUAL_HEX32(0xCBF43926, crc32(crc32(0, text, 4), text + 4, 5));  // in two parts
}

void test_positions_from_a_file() {
  const auto file = makeFile(kFour);
  TEST_ASSERT_EQUAL_UINT32(32 + 4 * 8, file.size());
  TEST_ASSERT_TRUE(map.load(file.data(), file.size(), 4) == MapError::None);
  TEST_ASSERT_EQUAL_UINT16(4, map.leds());
  TEST_ASSERT_EQUAL_UINT32(77, map.id());
  TEST_ASSERT_EQUAL_UINT8(3, map.shape().dims);
  TEST_ASSERT_FLOAT_WITHIN(0.001f, 0.3f, map.shape().baseRadius);
  TEST_ASSERT_FLOAT_WITHIN(0.001f, 0.05f, map.shape().spacing);

  TEST_ASSERT_FLOAT_WITHIN(0.001f, 0.0f, map[0].turn);
  TEST_ASSERT_FLOAT_WITHIN(0.001f, 0.3f, map[0].radius);
  TEST_ASSERT_FLOAT_WITHIN(0.001f, 0.25f, map[1].turn);
  TEST_ASSERT_FLOAT_WITHIN(0.001f, 0.25f, map[1].height);
  TEST_ASSERT_FLOAT_WITHIN(0.001f, 0.5f, map[2].turn);
  TEST_ASSERT_FLOAT_WITHIN(0.001f, 0.75f, map[3].turn);
  TEST_ASSERT_FLOAT_WITHIN(0.001f, 1.0f, map[3].height);
  TEST_ASSERT_EQUAL_UINT8(kInterpolated, map[2].flags);
  TEST_ASSERT_EQUAL_UINT16(2, map[2].index);
}

void test_a_longer_or_shorter_string_than_the_map() {
  const auto file = makeFile(kFour);
  TEST_ASSERT_TRUE(map.load(file.data(), file.size(), 6) == MapError::None);
  TEST_ASSERT_EQUAL_UINT16(6, map.leds());
  TEST_ASSERT_EQUAL_UINT8(kUnknown, map[5].flags);
  TEST_ASSERT_TRUE(map.load(file.data(), file.size(), 2) == MapError::None);
  TEST_ASSERT_EQUAL_UINT16(2, map.leds());
}

void test_damaged_files_change_nothing() {
  const auto good = makeFile(kFour);
  TEST_ASSERT_TRUE(map.load(good.data(), good.size(), 4) == MapError::None);

  for (size_t i = 0; i < good.size(); ++i) {  // every byte counts
    auto bad = good;
    bad[i] ^= 0x10;
    TEST_ASSERT_FALSE(map.load(bad.data(), bad.size(), 4) == MapError::None);
  }
  for (size_t length = 0; length < good.size(); ++length) {
    TEST_ASSERT_FALSE(checkMap(good.data(), length) == MapError::None);
  }
  TEST_ASSERT_EQUAL_UINT32(77, map.id());
  TEST_ASSERT_FLOAT_WITHIN(0.001f, 0.25f, map[1].turn);

  auto bad = good;
  bad[0] = 'X';
  TEST_ASSERT_TRUE(checkMap(bad.data(), bad.size()) == MapError::NotAMap);
  bad = good;
  bad[4] = 2;
  TEST_ASSERT_TRUE(checkMap(bad.data(), bad.size()) == MapError::UnknownVersion);
  bad = good;
  bad.push_back(0);
  TEST_ASSERT_TRUE(checkMap(bad.data(), bad.size()) == MapError::BadLength);
  bad = good;
  bad.back() ^= 1;
  TEST_ASSERT_TRUE(checkMap(bad.data(), bad.size()) == MapError::BadChecksum);
  TEST_ASSERT_TRUE(checkMap(makeFile(kFour, 4).data(), good.size()) == MapError::BadShape);
  TEST_ASSERT_TRUE(std::strlen(mapErrorText(MapError::BadShape)) > 0);
}

void test_the_largest_map() {
  std::vector<MapRecord> records(kMaxLeds);
  for (uint16_t i = 0; i < kMaxLeds; ++i) records[i] = {int16_t(i), int16_t(i * 20), int16_t(-i), 100, 0};
  const auto file = makeFile(records);
  TEST_ASSERT_EQUAL_UINT32(4832, file.size());
  TEST_ASSERT_TRUE(map.load(file.data(), file.size(), kMaxLeds) == MapError::None);
  TEST_ASSERT_EQUAL_UINT16(kMaxLeds - 1, map[kMaxLeds - 1].index);
}

void test_the_guess_climbs_evenly() {
  map.guess(300, 10);
  TEST_ASSERT_EQUAL_UINT32(0, map.id());
  TEST_ASSERT_EQUAL_UINT8(1, map.shape().dims);
  TEST_ASSERT_FLOAT_WITHIN(0.001f, 0.0f, map[0].height);
  TEST_ASSERT_FLOAT_WITHIN(0.001f, 1.0f, map[299].height);
  float longest = 0.0f, shortest = 1.0f;
  for (uint16_t i = 1; i < 300; ++i) {
    TEST_ASSERT_TRUE(map[i].height > map[i - 1].height);
    if (i >= 280) continue;  // near the tip a winding is hardly longer than the gap itself
    const float dx = map[i].x - map[i - 1].x, dy = map[i].y - map[i - 1].y, dz = map[i].z - map[i - 1].z;
    const float gap = std::sqrt(dx * dx + dy * dy + dz * dz);
    if (gap > longest) longest = gap;
    if (gap < shortest) shortest = gap;
  }
  TEST_ASSERT_TRUE_MESSAGE(longest < 1.3f * shortest, "the string lies evenly on the cone");
}

void test_the_smallest_strings() {
  map.guess(1, 10);
  TEST_ASSERT_EQUAL_UINT16(1, map.leds());
  map.guess(kMaxLeds + 100, 10);
  TEST_ASSERT_EQUAL_UINT16(kMaxLeds, map.leds());
}

}  // namespace

void setUp() {}
void tearDown() {}

int main() {
  UNITY_BEGIN();
  RUN_TEST(test_checksum_is_the_common_one);
  RUN_TEST(test_positions_from_a_file);
  RUN_TEST(test_a_longer_or_shorter_string_than_the_map);
  RUN_TEST(test_damaged_files_change_nothing);
  RUN_TEST(test_the_largest_map);
  RUN_TEST(test_the_guess_climbs_evenly);
  RUN_TEST(test_the_smallest_strings);
  return UNITY_END();
}
