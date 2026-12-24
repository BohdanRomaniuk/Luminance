#pragma once

#include <Arduino.h>

#include <cstdint>

#include "shared.h"

// What survives a power cut. Settings are kept in the ESP32's built-in key-value store
// ("NVS"), which spreads writes over the flash chip by itself; the map with the LED positions
// is a file in the data area.
//
// The password of the home Wi-Fi is stored here and nowhere else. It is never printed to the
// serial port and never sent back over the network.
namespace storage {

void begin();

// Anything not stored yet, or out of range, comes back as its default.
void load(Choices& choices);
// Writes only the values that differ from what is stored.
void save(const Choices& choices);

String name();
void setName(const String& name);
String timeZone();
void setTimeZone(const String& rule);

// The home network; an empty name if there is none.
String homeName();
String homePassword();
void setHome(const String& name, const String& password);
void forgetHome();

// The password of the controller's own network, different for every controller. Made up the
// first time it is asked for, which must be after the radio has started: it is the source of
// the random numbers.
String ownPassword();

LayoutFile layout();  // length 0 if there is none, or a damaged one
bool setLayout(const uint8_t* file, size_t length);
void forgetLayout();

// Back to the state of a new controller. The password of the own network stays, because the
// phones know it.
void eraseAll();

}  // namespace storage
