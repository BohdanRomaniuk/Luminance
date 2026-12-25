#include "shared.h"

#include <esp_heap_caps.h>

#include <cstring>

#include "config.h"

Shared shared;
tree::Scan scan;

// Not ESP.getFreeHeap(): that includes memory which can only be used for whole words.
uint32_t freeMemory() { return heap_caps_get_free_size(MALLOC_CAP_8BIT); }
uint32_t leastFreeMemory() { return heap_caps_get_minimum_free_size(MALLOC_CAP_8BIT); }

bool roomInMemory(size_t bytes) {
  return heap_caps_get_largest_free_block(MALLOC_CAP_8BIT) >= bytes && freeMemory() >= bytes + config::kSpareMemory;
}

Choices::Choices() {
  for (uint8_t i = 0; i < tree::kEffectCount; ++i) params[i] = tree::initialParams(tree::EffectId(i));
  setText("Merry Christmas!");
}

void Choices::setText(const char* value) {
  size_t length = std::strlen(value);
  if (length >= sizeof text) {
    length = sizeof text - 1;
    while (length > 0 && (uint8_t(value[length]) & 0xC0) == 0x80) --length;
  }
  std::memcpy(text, value, length);
  text[length] = '\0';
}

void Shared::begin(const Choices& choices) {
  lock_ = xSemaphoreCreateMutex();
  choices_ = choices;
}

Choices Shared::choices() {
  lock();
  Choices copy = choices_;
  unlock();
  return copy;
}

tree::Settings Shared::settings() {
  lock();
  tree::Settings copy = choices_.settings;
  unlock();
  return copy;
}

void Shared::adopt(const tree::Settings& settings, uint32_t version) {
  lock();
  if (version_.load() == version) {
    choices_.settings.set(tree::Setting::On, settings.get(tree::Setting::On));
    choices_.settings.set(tree::Setting::Effect, settings.get(tree::Setting::Effect));
    ++version_;  // not `unsaved_`: after a power cut the timer finds out by itself
  }
  unlock();
}

bool Shared::dueForSaving(uint32_t forMs) {
  lock();
  const bool due = unsaved_ && millis() - changedAtMs_ >= forMs;
  if (due) unsaved_ = false;
  unlock();
  return due;
}

Status Shared::status() {
  lock();
  Status copy = status_;
  unlock();
  return copy;
}

void Shared::setStatus(const Status& status) {
  lock();
  status_ = status;
  unlock();
}

uint16_t Shared::picture(uint8_t* rgb) {
  lock();
  const uint16_t leds = pictureLeds_;
  std::memcpy(rgb, picture_, size_t(leds) * 3);
  unlock();
  return leds;
}

void Shared::setPicture(const uint8_t* rgb, uint16_t leds) {
  if (leds > tree::kMaxLeds) leds = tree::kMaxLeds;
  lock();
  std::memcpy(picture_, rgb, size_t(leds) * 3);
  pictureLeds_ = leds;
  unlock();
}
