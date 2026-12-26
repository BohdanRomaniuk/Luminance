#pragma once

#include <Arduino.h>
#include <FS.h>

#include <cstdint>

#include "shared.h"
#include "tree/film.h"

// What survives a power cut. Settings are kept in the ESP32's built-in key-value store
// ("NVS"), which spreads writes over the flash chip by itself; the map with the LED positions
// and the user's own pictures are files in the data area. Once the network task has started,
// all of it belongs to that task.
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

FileData layout();  // length 0 if there is none, or a damaged one
bool setLayout(const uint8_t* file, size_t length);
void forgetLayout();

// The user's own pictures, a file for each place from 0 to tree::kFilmSlots - 1.
struct FilmEntry {
  size_t bytes = 0;  // 0: the place is empty
  tree::FilmHeader header;
};
const FilmEntry& filmEntry(uint8_t slot);
File openFilm(uint8_t slot);  // to be read piece by piece
FileData film(uint8_t slot);  // as a whole; length 0 if it is not there, damaged or too large for the memory
void forgetFilm(uint8_t slot);

// Stores a picture that arrives in pieces. What was in its place before stays until the new one
// has been read back without an error.
class FilmWriter {
 public:
  bool begin();
  bool add(const uint8_t* piece, size_t length);
  tree::FilmError problem() const { return check_.result(); }  // once all pieces are there
  bool finish(uint8_t slot);
  void cancel();

 private:
  File file_;
  size_t length_ = 0;
  tree::FilmCheck check_;
};

// Back to the state of a new controller. The password of the own network stays, because the
// phones know it.
void eraseAll();

}  // namespace storage
