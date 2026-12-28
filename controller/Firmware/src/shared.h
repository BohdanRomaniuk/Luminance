#pragma once

#include <Arduino.h>

#include <atomic>
#include <memory>
#include <utility>

#include "tree/engine.h"
#include "tree/scan.h"
#include "tree/settings.h"

// The firmware runs as two independent tasks:
//
//   lights   draws the tree, 50 pictures a second (main.cpp, core 1);
//   network  Wi-Fi, the clock, the web page, the app and updates (network.cpp, core 0).
//
// The lights never wait for the network: a slow phone or a missing router cannot make them
// stutter. The two tasks only meet here, exchanging copies of data under a lock.

// All that the user has chosen: what is stored, and what the lights task works from.
struct Choices {
  tree::Settings settings;
  tree::ParamValues params[tree::kEffectCount];
  char text[tree::kMaxTextBytes] = "";

  Choices();
  void setText(const char* value);  // cut at the end of a character if it is too long
};

// What the lights task is doing, for the page and the app.
struct Status {
  uint32_t uptimeS = 0;
  tree::EngineState engine;
  uint32_t layoutId = 0;   // 0: no scan yet, the positions are guessed
  uint8_t layoutDims = 1;  // see tree::TreeShape
  uint8_t fps = 0;         // pictures sent in the last second
};

struct ShowRequest {
  tree::Overlay overlay = tree::Overlay::None;
  uint16_t led = 0;
  uint32_t forMs = 0;
};

// A file in memory; length 0: there is none.
struct FileData {
  std::unique_ptr<uint8_t[]> data;
  size_t length = 0;
};

// One of the user's own pictures.
struct FilmFile {
  int8_t slot = -1;  // -1: none, let go of the one before
  FileData file;     // length 0: this place is empty
};

// A picture that is just being drawn in the app.
struct Drawing {
  FileData file;
  uint32_t forMs = 0;
};

class Shared {
 public:
  void begin(const Choices& choices);

  Choices choices();
  tree::Settings settings();

  // Change what the user has chosen: `edit` gets the Choices and may alter them. It runs
  // under the lock, so it must be short.
  template <typename Edit>
  void change(Edit edit) {
    lock();
    edit(choices_);
    ++version_;
    unsaved_ = true;
    changedAtMs_ = millis();
    unlock();
  }

  // Goes up with every change; tells the lights task and the app that there is something new.
  uint32_t version() const { return version_.load(); }
  void picturesChanged() { ++version_; }

  // Lights task: the timer or the favourites have changed a setting. Nothing happens if the
  // user has changed something since `version`: that counts more.
  void adopt(const tree::Settings& settings, uint32_t version);

  // Network task: true once a change has rested for `forMs` and has to be stored.
  bool dueForSaving(uint32_t forMs);

  Status status();
  void setStatus(const Status& status);

  // The picture the LEDs show, 3 bytes for each. Returns the number of LEDs.
  uint16_t picture(uint8_t* rgb);
  void setPicture(const uint8_t* rgb, uint16_t leds);

  // Handing over from the network task to the lights task. Each thing is taken once, and only the
  // last one counts. A layout with length 0 means "forget the map".
  void show(const ShowRequest& request) { give(show_, request); }
  bool takeShow(ShowRequest& request) { return take(show_, request); }
  void giveLayout(FileData file) { give(layout_, std::move(file)); }
  bool takeLayout(FileData& file) { return take(layout_, file); }
  void giveDrawing(Drawing drawing) { give(drawing_, std::move(drawing)); }
  bool takeDrawing(Drawing& drawing) { return take(drawing_, drawing); }
  void giveFilm(FilmFile film) { give(film_, std::move(film)); }
  bool takeFilm(FilmFile& film) { return take(film_, film); }

  // The other way round: the lights task asks for a film. An order is a place, or -1 for none, and a
  // number that makes it different from the one before.
  void orderFilm(int8_t slot) { filmOrder_ = ((filmOrder_.load() | 0xFFu) + 1u) | uint8_t(slot); }
  uint32_t filmOrder() const { return filmOrder_.load(); }
  static int8_t slotOf(uint32_t filmOrder) { return int8_t(filmOrder & 0xFFu); }

 private:
  template <typename T>
  struct Box {
    T content;
    std::atomic<bool> full{false};
  };
  template <typename T>
  void give(Box<T>& box, T content) {
    lock();
    box.content = std::move(content);
    box.full = true;
    unlock();
  }
  template <typename T>
  bool take(Box<T>& box, T& content) {
    if (!box.full.load()) return false;
    lock();
    content = std::move(box.content);
    box.content = T();
    box.full = false;
    unlock();
    return true;
  }

  void lock() { xSemaphoreTake(lock_, portMAX_DELAY); }
  void unlock() { xSemaphoreGive(lock_); }

  SemaphoreHandle_t lock_ = nullptr;
  Choices choices_;
  std::atomic<uint32_t> version_{1};
  bool unsaved_ = false;
  uint32_t changedAtMs_ = 0;
  Status status_;
  uint8_t picture_[size_t(tree::kMaxLeds) * 3] = {};
  uint16_t pictureLeds_ = 0;
  Box<ShowRequest> show_;
  Box<FileData> layout_;
  Box<Drawing> drawing_;
  Box<FilmFile> film_;
  std::atomic<uint32_t> filmOrder_{0xFF};
};

// Free memory in bytes: now, and the least there has ever been since the start.
uint32_t freeMemory();
uint32_t leastFreeMemory();
// Whether there is room for something of this size, leaving the network what it needs.
bool roomInMemory(size_t bytes);

extern Shared shared;
extern tree::Scan scan;  // has its own rules for the two tasks, see tree/scan.h
