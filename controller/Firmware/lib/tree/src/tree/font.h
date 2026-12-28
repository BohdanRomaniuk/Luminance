#pragma once

#include <cstddef>
#include <cstdint>

namespace tree {

// Capital letters of 5 x 7 points for texts running over the tree: Latin, Ukrainian, digits
// and punctuation. Small letters are shown as capitals, because with a few hundred LEDs
// nothing finer can be read.
constexpr uint8_t kGlyphColumns = 5;
constexpr uint8_t kGlyphRows = 7;
constexpr uint8_t kGlyphAdvance = 6;  // with the gap to the next letter

// The next character of a UTF-8 text; moves `text` on. 0 at the end, 0xFFFD for a damaged one.
uint32_t nextCharacter(const char*& text);

// The 5 columns of a character, lowest bit at the top. A character without a picture is
// shown as a question mark.
const uint8_t* glyph(uint32_t character);

// Writes the columns of a whole text, 6 for each character. Returns how many were written.
size_t textColumns(const char* text, uint8_t* columns, size_t size);

}  // namespace tree
