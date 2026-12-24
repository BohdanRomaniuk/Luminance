#include "boot_guard.h"

#include <Arduino.h>

#include <esp_ota_ops.h>
#include <esp_system.h>

#include "tree/boot_guard.h"

namespace bootguard {

namespace {

// Firmware that has run this long is taken to work.
constexpr uint32_t kTrustedAfterMs = 30000;

// In memory that keeps its contents through a restart, though not through a power cut.
RTC_NOINIT_ATTR tree::BootRecord record;
bool trusted = false;

// A drop in the supply voltage also restarts the chip, but says nothing about the
// firmware, so it does not count.
bool wasCrash(esp_reset_reason_t reason) {
  return reason == ESP_RST_PANIC || reason == ESP_RST_INT_WDT || reason == ESP_RST_TASK_WDT ||
         reason == ESP_RST_WDT;
}

}  // namespace

void begin() {
  if (!tree::recordStart(record, wasCrash(esp_reset_reason()))) return;

  const esp_partition_t* previous = esp_ota_get_next_update_partition(nullptr);
  // Fails, and changes nothing, if that slot does not hold intact firmware.
  if (previous != nullptr && esp_ota_set_boot_partition(previous) == ESP_OK) {
    Serial.println("This firmware keeps crashing at start-up. Going back to the previous one.");
    Serial.flush();
    esp_restart();
  }
}

void poll(uint32_t uptimeMs) {
  if (trusted || uptimeMs < kTrustedAfterMs) return;
  trusted = true;
  tree::recordHealthyRun(record);
}

const char* startReason() {
  switch (esp_reset_reason()) {
    case ESP_RST_POWERON:
    case ESP_RST_EXT:
      return "power";
    case ESP_RST_SW:
      return "restart";
    case ESP_RST_PANIC:
      return "crash";
    case ESP_RST_INT_WDT:
    case ESP_RST_TASK_WDT:
    case ESP_RST_WDT:
      return "watchdog";
    case ESP_RST_BROWNOUT:
      return "brownout";
    default:
      return "other";
  }
}

}  // namespace bootguard
