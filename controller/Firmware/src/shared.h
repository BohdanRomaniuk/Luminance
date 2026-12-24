#pragma once

#include <Arduino.h>

#include <atomic>
#include <memory>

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

// A file with LED positions on its way to the lights task; length 0 means "forget the map".
struct LayoutFile {
  std::unique_ptr<uint8_t[]> data;
  size_t length = 0;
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

  // Handing over from the network task to the lights task; each request is taken once.
  void show(const ShowRequest& request);
  bool takeShow(ShowRequest& request);
  void giveLayout(LayoutFile file);
  bool takeLayout(LayoutFile& file);

 private:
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
  ShowRequest show_;
  std::atomic<bool> showWaiting_{false};
  LayoutFile layout_;
  std::atomic<bool> layoutWaiting_{false};
};

extern Shared shared;
extern tree::Scan scan;  // has its own rules for the two tasks, see tree/scan.h
