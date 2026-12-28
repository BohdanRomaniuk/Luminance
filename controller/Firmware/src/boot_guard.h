#pragma once

#include <cstdint>

// Goes back to the previously installed firmware if this one keeps crashing at start-up.
// The reasoning is in lib/tree/src/tree/boot_guard.h.
namespace bootguard {

// Call first thing in setup(). Does not return if it switches firmware.
void begin();

// Call from loop() with the time since start-up.
void poll(uint32_t uptimeMs);

// Why the controller last started: "power", "restart", "crash", "watchdog", "brownout"
// or "other".
const char* startReason();

}  // namespace bootguard
