#include "tree/boot_guard.h"

namespace tree {

namespace {

constexpr uint32_t kMarker = 0x1E57A12E;

}  // namespace

bool recordStart(BootRecord& record, bool previousRunCrashed) {
  if (record.marker != kMarker || !previousRunCrashed) {
    record.marker = kMarker;
    record.earlyCrashes = 0;
    return false;
  }
  if (++record.earlyCrashes < kCrashesBeforeGoingBack) return false;
  record.earlyCrashes = 0;  // if going back turns out to be impossible, count afresh
  return true;
}

void recordHealthyRun(BootRecord& record) {
  record.marker = kMarker;
  record.earlyCrashes = 0;
}

}  // namespace tree
