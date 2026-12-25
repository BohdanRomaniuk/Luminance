#pragma once

#include <cstdint>

// LUMINANCE_VERSION comes from version.txt in the root folder of the repository, through
// extra_script.py.
#ifndef LUMINANCE_VERSION
#error "LUMINANCE_VERSION is not set: build with PlatformIO, which reads version.txt"
#endif

// What describes the controller board and is not worth a setting. Everything the user is
// expected to change is a setting, listed in lib/tree/src/tree/settings.h: the pin of the LED
// string, the number of LEDs, the power supply and so on.
namespace config {

// ---- Board (ESP32 DevKit) ----

constexpr int8_t kPinStatusLed = 2;  // blue LED on the board; -1 if the board has none
constexpr int8_t kPinButton = 0;     // "BOOT" button on the board; -1 if the board has none

// ---- Pictures ----

constexpr uint32_t kFrameMs = 20;  // 50 pictures per second

// ---- Network ----

// The controller's own Wi-Fi network is called "Luminance-A1B2" and its address in the home
// network http://luminance-a1b2.local; the last part comes from the number of the chip.
constexpr char kOwnNetwork[] = "Luminance-";
constexpr char kHost[] = "luminance-";
constexpr char kName[] = "Luminance";  // shown in the app until the user chooses a name

// The address in the own network. Phones only offer to open the page by themselves if the
// address is not one of those reserved for home networks.
constexpr uint8_t kOwnAddress[4] = {4, 3, 2, 1};

// The button: opens the own network after 3 s, and after 12 s everything is forgotten.
constexpr uint32_t kButtonOpenMs = 3000;
constexpr uint32_t kButtonResetMs = 12000;

// ---- Clock ----

// The time zone until the app or the page has set another one, as a POSIX "TZ" rule. This is
// Kyiv: UTC+2, and UTC+3 from the last Sunday of March to the last Sunday of October.
constexpr char kTimeZone[] = "EET-2EEST,M3.5.0/3,M10.5.0/4";

constexpr char kNtpServer1[] = "pool.ntp.org";
constexpr char kNtpServer2[] = "time.google.com";
constexpr char kNtpServer3[] = "time.cloudflare.com";

// ---- Memory ----

// What a picture of the user's own must leave over for the network, in bytes. The pictures are by far
// the largest things in memory that come and go.
constexpr uint32_t kSpareMemory = 24 * 1024;

// ---- Storage ----

// Changes are written to the flash memory this long after the last one, so that moving a
// slider does not wear it out.
constexpr uint32_t kSaveAfterMs = 2000;

}  // namespace config
