// The user's own pictures: damaged files are refused, the right picture is shown at the right time, and the
// example in the firmware is the one the app has.

#include <unity.h>

#include <algorithm>
#include <cstdio>
#include <cstring>
#include <string>
#include <vector>

#include "tree/film.h"
#include "tree/led_map.h"

using namespace tree;

namespace {

struct Frame {
  uint16_t ms;
  std::vector<uint8_t> points;
};

std::vector<uint8_t> filmFile(uint8_t width, uint8_t height, const std::vector<uint8_t>& colors, const std::vector<Frame>& frames) {
  FilmHeader header{};
  std::memcpy(header.magic, "LFLM", 4);
  header.version = 1;
  header.width = width;
  header.height = height;
  header.colors = uint8_t(colors.size() / 3);
  header.frames = uint16_t(frames.size());
  std::vector<uint8_t> file(sizeof header);
  file.insert(file.end(), colors.begin(), colors.end());
  for (const Frame& frame : frames) {
    file.push_back(uint8_t(frame.ms));
    file.push_back(uint8_t(frame.ms >> 8));
  }
  for (const Frame& frame : frames) file.insert(file.end(), frame.points.begin(), frame.points.end());
  header.crc = crc32(crc32(0, reinterpret_cast<const uint8_t*>(&header), offsetof(FilmHeader, crc)), file.data() + sizeof header,
                     file.size() - sizeof header);
  std::memcpy(file.data(), &header, sizeof header);
  return file;
}

// 2 x 3 points, red and blue, three pictures of 100, 300 and 200 ms.
std::vector<uint8_t> small() {
  return filmFile(2, 3, {200, 10, 20, 0, 0, 250}, {{100, {0, 1, 2, 0, 1, 2}}, {300, {1, 1, 1, 1, 1, 1}}, {200, {2, 2, 2, 2, 2, 2}}});
}

// Whole, and in pieces of several lengths: the answer must be the same.
FilmError check(const std::vector<uint8_t>& file) {
  const FilmError whole = checkFilm(file.data(), file.size());
  for (const size_t piece : {size_t(1), size_t(7), size_t(17), size_t(1000)}) {
    FilmCheck check;
    for (size_t at = 0; at < file.size(); at += piece) check.add(file.data() + at, std::min(piece, file.size() - at));
    TEST_ASSERT_TRUE(check.result() == whole);
  }
  return whole;
}

void test_a_good_film_is_read() {
  const auto file = small();
  TEST_ASSERT_TRUE(check(file) == FilmError::None);
  const Film film(file.data());
  TEST_ASSERT_EQUAL_UINT16(3, film.frames());
  TEST_ASSERT_EQUAL_UINT8(2, film.width());
  TEST_ASSERT_EQUAL_UINT8(3, film.height());
  const Color ground{1.0f, 2.0f, 3.0f};
  TEST_ASSERT_EQUAL_FLOAT(1.0f, film.point(0, 0, 0, ground).r);
  TEST_ASSERT_EQUAL_FLOAT(200.0f, film.point(0, 1, 0, ground).r);
  TEST_ASSERT_EQUAL_FLOAT(250.0f, film.point(0, 0, 1, ground).b);
  TEST_ASSERT_EQUAL_FLOAT(250.0f, film.point(0, 1, 2, ground).b);
  TEST_ASSERT_EQUAL_FLOAT(200.0f, film.point(1, 1, 2, ground).r);
  for (const int32_t outside : {-1, 2, 3}) TEST_ASSERT_EQUAL_FLOAT(3.0f, film.point(1, outside, 1, ground).b);
  for (const int32_t outside : {-1, 3}) TEST_ASSERT_EQUAL_FLOAT(3.0f, film.point(1, 0, outside, ground).b);
  TEST_ASSERT_EQUAL_FLOAT(3.0f, film.point(3, 0, 0, ground).b);
}

void test_damaged_files_are_refused() {
  const auto good = small();
  TEST_ASSERT_TRUE(FilmCheck().result() == FilmError::TooShort);
  TEST_ASSERT_TRUE(checkFilm(good.data(), 10) == FilmError::TooShort);
  TEST_ASSERT_TRUE(checkFilm(good.data(), good.size() - 1) == FilmError::BadLength);
  auto file = good;
  file.push_back(0);
  TEST_ASSERT_TRUE(check(file) == FilmError::BadLength);
  file = good;
  file[0] = 'X';
  TEST_ASSERT_TRUE(check(file) == FilmError::NotAFilm);
  file = good;
  file[4] = 2;
  TEST_ASSERT_TRUE(check(file) == FilmError::UnknownVersion);
  for (const size_t at : {size_t(5), size_t(6), size_t(8)}) {  // no width, no height, no pictures
    file = good;
    file[at] = 0;
    TEST_ASSERT_TRUE(check(file) == FilmError::BadSize);
  }
  file = good;
  file[5] = kMaxFilmSide + 1;
  TEST_ASSERT_TRUE(check(file) == FilmError::BadSize);
  for (size_t i = 10; i < good.size(); ++i) {  // every byte counts
    file = good;
    file[i] ^= 0x40;
    TEST_ASSERT_TRUE(check(file) == FilmError::BadChecksum);
  }
  TEST_ASSERT_TRUE(check(filmFile(1, 1, {9, 9, 9}, {{9, {1}}})) == FilmError::BadTimes);
  TEST_ASSERT_TRUE(check(filmFile(1, 1, {9, 9, 9}, {{10, {2}}})) == FilmError::BadPoints);
  TEST_ASSERT_TRUE(check(filmFile(1, 1, {}, {{10, {0}}})) == FilmError::None);  // an empty picture
  for (uint8_t error = 1; error <= uint8_t(FilmError::BadPoints); ++error) TEST_ASSERT_TRUE(std::strlen(filmErrorText(FilmError(error))) > 10);
}

void test_the_longest_film_fits() {
  const std::vector<Frame> many(31, Frame{100, std::vector<uint8_t>(32 * 32, 255)});
  const auto file = filmFile(32, 32, std::vector<uint8_t>(765, 7), many);
  TEST_ASSERT_TRUE(file.size() <= kMaxFilmFile);
  TEST_ASSERT_TRUE(check(file) == FilmError::None);
  TEST_ASSERT_EQUAL_FLOAT(7.0f, Film(file.data()).point(30, 31, 31, Color{}).g);
  auto longer = many;
  longer.push_back(many[0]);
  TEST_ASSERT_TRUE(check(filmFile(32, 32, std::vector<uint8_t>(765, 7), longer)) == FilmError::BadSize);
}

void test_pictures_follow_each_other() {
  const auto file = small();  // 0.6 s
  const Film film(file.data());
  const struct { float t; uint16_t now; } cases[] = {{0.0f, 0}, {0.05f, 0}, {0.15f, 1}, {0.35f, 1}, {0.45f, 2}, {0.55f, 2}, {0.65f, 0}, {60.15f, 1}};
  for (const auto& one : cases) {
    const Film::Moment moment = film.at(one.t, 0.0f);
    TEST_ASSERT_EQUAL_UINT16(one.now, moment.now);
    TEST_ASSERT_EQUAL_UINT16((one.now + 1) % 3, moment.next);
    TEST_ASSERT_EQUAL_FLOAT(0.0f, moment.share);
  }
  TEST_ASSERT_EQUAL_FLOAT(0.0f, film.at(0.24f, 0.5f).share);  // the second one, before its middle ...
  TEST_ASSERT_FLOAT_WITHIN(0.02f, 0.5f, film.at(0.325f, 0.5f).share);  // ... half-way to the next ...
  TEST_ASSERT_TRUE(film.at(0.395f, 0.5f).share > 0.95f);  // ... and nearly there
}

void test_nothing_jumps_when_the_clock_starts_again() {
  for (const uint16_t ms : {uint16_t(10), uint16_t(130), uint16_t(1777), uint16_t(60000)}) {
    const auto file = filmFile(1, 1, {9, 9, 9}, {{ms, {1}}, {uint16_t(ms / 2 + 5), {0}}, {ms, {1}}});
    const Film film(file.data());
    const Film::Moment last = film.at(4095.9995f, 1.0f), first = film.at(0.0f, 1.0f);
    TEST_ASSERT_EQUAL_UINT16(first.now, last.share > 0.5f ? last.next : last.now);
    TEST_ASSERT_TRUE(last.share > 0.9f || last.now == first.now);
  }
}

void test_a_still_picture_stays() {
  const auto file = filmFile(1, 1, {9, 9, 9}, {{1000, {1}}});
  for (const float t : {0.0f, 0.99f, 1.5f, 4000.0f}) {
    const Film::Moment moment = Film(file.data()).at(t, 1.0f);
    TEST_ASSERT_EQUAL_UINT16(0, moment.now);
    TEST_ASSERT_EQUAL_FLOAT(0.0f, moment.share);
  }
  TEST_ASSERT_EQUAL_FLOAT(5.0f, Film().point(0, 0, 0, Color{5.0f, 5.0f, 5.0f}).r);  // no film: only ground
}

void test_the_example_is_the_one_of_the_app() {
  TEST_ASSERT_TRUE(checkFilm(kSampleFilm, kSampleFilmSize) == FilmError::None);
  const std::string here = __FILE__;
  const size_t end = here.rfind("controller");
  const std::string path = (end == std::string::npos ? std::string("../../") : here.substr(0, end)) + "shared/sample.film";
  FILE* file = std::fopen(path.c_str(), "rb");
  TEST_ASSERT_NOT_NULL_MESSAGE(file, path.c_str());
  uint8_t bytes[2048];
  const size_t length = std::fread(bytes, 1, sizeof bytes, file);
  std::fclose(file);
  TEST_ASSERT_EQUAL_UINT32(kSampleFilmSize, length);
  TEST_ASSERT_EQUAL_MEMORY(kSampleFilm, bytes, length);
}

}  // namespace

void setUp() {}
void tearDown() {}

int main() {
  UNITY_BEGIN();
  RUN_TEST(test_a_good_film_is_read);
  RUN_TEST(test_damaged_files_are_refused);
  RUN_TEST(test_the_longest_film_fits);
  RUN_TEST(test_pictures_follow_each_other);
  RUN_TEST(test_nothing_jumps_when_the_clock_starts_again);
  RUN_TEST(test_a_still_picture_stays);
  RUN_TEST(test_the_example_is_the_one_of_the_app);
  return UNITY_END();
}
