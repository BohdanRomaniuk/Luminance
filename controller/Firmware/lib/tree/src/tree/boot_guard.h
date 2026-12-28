#pragma once

#include <cstdint>

namespace tree {

// Protection against firmware that cannot stay up.
//
// A controller has room for two firmwares: the one that runs and the one that was
// installed before it. If the running one crashes several times in a row, each time
// before it has run for long, it is evidently broken and the controller should go back
// to the other one. A bad update over Wi-Fi then does not leave the tree dark until
// somebody arrives with a USB cable.
//
// This is the part that keeps count. The firmware supplies the memory (a kind that keeps
// its contents through a restart but not through a power cut) and does the switching.

// Must stay a plain struct without initial values: the memory it lives in is deliberately
// not cleared at start-up.
struct BootRecord {
  uint32_t marker;        // tells a record written by this code from memory never written
  uint32_t earlyCrashes;  // crashes in a row with no healthy run in between
};

constexpr uint32_t kCrashesBeforeGoingBack = 3;

// Call once at start-up, saying whether the previous run ended in a crash. Returns true
// when it is time to go back to the previous firmware.
bool recordStart(BootRecord& record, bool previousRunCrashed);

// Call once the firmware has run long enough to be trusted.
void recordHealthyRun(BootRecord& record);

}  // namespace tree
