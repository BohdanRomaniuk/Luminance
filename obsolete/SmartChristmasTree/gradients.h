//sunsetPalette rgiPalette retroPalette +analogousPalette pinkPalette +pinksplashPalette +landscapePalette +hult65Palette hult64Palette emeraldDragonPalette +blueCyanYellowPalette
//+RainbowColors_p +PartyColors_p CloudColors_p +LavaColors_p
DEFINE_GRADIENT_PALETTE(sunsetPalette)
{
  0, 120,  0,  0,
  22, 179, 22,  0,
  51, 255, 104,  0,
  85, 167, 22, 18,
  135, 100,  0, 103,
  198,  16,  0, 130,
  255,   0,  0, 160
};

DEFINE_GRADIENT_PALETTE(rgiPalette)
{
  0,   4,  1, 31,
  31,  55,  1, 16,
  63, 197,  3,  7,
  95,  59,  2, 17,
  127,   6,  2, 34,
  159,  39,  6, 33,
  191, 112, 13, 32,
  223,  56,  9, 35,
  255,  22,  6, 38
};

DEFINE_GRADIENT_PALETTE(retroPalette)
{
  0, 188, 135,  1,
  255,  46,  7,  1
};

DEFINE_GRADIENT_PALETTE(analogousPalette)
{
  0,   3,  0, 255,
  63,  23,  0, 255,
  127,  67,  0, 255,
  191, 142,  0, 45,
  255, 255,  0,  0
};

DEFINE_GRADIENT_PALETTE(pinkPalette)
{
  0, 126, 11, 255,
  127, 197,  1, 22,
  175, 210, 157, 172,
  221, 157,  3, 112,
  255, 157,  3, 112
};

DEFINE_GRADIENT_PALETTE(pinksplashPalette)
{
  0, 229,  1,  1,
  61, 242,  4, 63,
  101, 255, 12, 255,
  127, 249, 81, 252,
  153, 255, 11, 235,
  193, 244,  5, 68,
  255, 232,  1,  5
};

DEFINE_GRADIENT_PALETTE(landscapePalette)
{
  0,   0,  0,  0,
  37,   2, 25,  1,
  76,  15, 115,  5,
  127,  79, 213,  1,
  128, 126, 211, 47,
  130, 188, 209, 247,
  153, 144, 182, 205,
  204,  59, 117, 250,
  255,   1, 37, 192
};

DEFINE_GRADIENT_PALETTE(hult65Palette) {
  0, 247, 176, 247,
  48, 255, 136, 255,
  89, 220, 29, 226,
  160,   7, 82, 178,
  216,   1, 124, 109,
  255,   1, 124, 109
};

DEFINE_GRADIENT_PALETTE(hult64Palette)
{
  0,   1, 124, 109,
  66,   1, 93, 79,
  104,  52, 65,  1,
  130, 115, 127,  1,
  150,  52, 65,  1,
  201,   1, 86, 72,
  239,   0, 55, 45,
  255,   0, 55, 45
};

DEFINE_GRADIENT_PALETTE(emeraldDragonPalette)
{
  0,  97, 255,  1,
  101,  47, 133,  1,
  178,  13, 43,  1,
  255,   2, 10,  1
};

DEFINE_GRADIENT_PALETTE(blueCyanYellowPalette)
{
  0,   0,  0, 255,
  63,   0, 55, 255,
  127,   0, 255, 255,
  191,  42, 255, 45,
  255, 255, 255,  0
};

// Gray instead of white: white is too bright next to red and blue
const TProgmemPalette16 redWhiteBluePalette PROGMEM =
{
  CRGB::Red,  CRGB::Gray, CRGB::Blue, CRGB::Black,
  CRGB::Red,  CRGB::Gray, CRGB::Blue, CRGB::Black,
  CRGB::Red,  CRGB::Red,  CRGB::Gray, CRGB::Gray,
  CRGB::Blue, CRGB::Blue, CRGB::Black, CRGB::Black
};
