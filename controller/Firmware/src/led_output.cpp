#include "led_output.h"

#include <Arduino.h>
#include <driver/gpio.h>
#include <driver/spi_master.h>
#include <esp_heap_caps.h>

#include <cstring>

#include "tree/led_map.h"

namespace led {

namespace {

// One bit for an LED is a pulse, long for 1 and short for 0. It is sent as three SPI bits, 110
// or 100, of 375 ns each. Every kind of WS2812 sold accepts these lengths.
constexpr int kSpiHz = 80000000 / 30;
constexpr size_t kBytesPerLed = 9;  // 24 bits of 3 SPI bits
// The line rests before the first bit, so that it cannot be mistaken, and for 300 us after the
// last one: that silence tells the LEDs to show what they have received.
constexpr size_t kFrontBytes = 8;
constexpr size_t kLatchBytes = 100;
constexpr size_t kBufferBytes = kFrontBytes + size_t(tree::kMaxLeds) * kBytesPerLed + kLatchBytes;

spi_device_handle_t device = nullptr;
spi_transaction_t transfer = {};
uint8_t* buffer[2] = {nullptr, nullptr};  // one is filled while the other is being sent
uint8_t next = 0;
bool sending = false;
uint32_t code[256];  // the 24 SPI bits for every value of a byte

int8_t usedPin = -1;
uint16_t usedLeds = 0;
tree::OrderOffsets place = {1, 0, 2};

void makeCodes() {
  for (uint32_t value = 0; value < 256; ++value) {
    uint32_t bits = 0;
    for (int8_t bit = 7; bit >= 0; --bit) bits = (bits << 3) | (((value >> bit) & 1u) != 0 ? 0b110 : 0b100);
    code[value] = bits;
  }
}

inline void put(uint8_t* out, uint8_t value) {
  const uint32_t bits = code[value];
  out[0] = uint8_t(bits >> 16);
  out[1] = uint8_t(bits >> 8);
  out[2] = uint8_t(bits);
}

// `rgb` nullptr: all dark.
void send(const uint8_t* rgb, uint16_t leds) {
  if (device == nullptr) return;
  uint8_t* out = buffer[next];
  uint8_t* at = out + kFrontBytes;
  for (uint16_t i = 0; i < leds; ++i, at += kBytesPerLed) {
    put(at + size_t(place.red) * 3, rgb != nullptr ? *rgb++ : 0);
    put(at + size_t(place.green) * 3, rgb != nullptr ? *rgb++ : 0);
    put(at + size_t(place.blue) * 3, rgb != nullptr ? *rgb++ : 0);
  }
  std::memset(at, 0, kLatchBytes);

  wait();
  transfer.length = (size_t(at - out) + kLatchBytes) * 8;
  transfer.tx_buffer = out;
  sending = spi_device_queue_trans(device, &transfer, portMAX_DELAY) == ESP_OK;
  next ^= 1;
}

bool openPin(uint8_t pin) {
  spi_bus_config_t bus = {};
  bus.mosi_io_num = pin;
  bus.miso_io_num = -1;
  bus.sclk_io_num = -1;
  bus.quadwp_io_num = -1;
  bus.quadhd_io_num = -1;
  bus.max_transfer_sz = kBufferBytes;
  if (spi_bus_initialize(SPI2_HOST, &bus, SPI_DMA_CH_AUTO) != ESP_OK) return false;

  spi_device_interface_config_t config = {};
  config.clock_speed_hz = kSpiHz;
  config.spics_io_num = -1;
  config.queue_size = 1;
  if (spi_bus_add_device(SPI2_HOST, &config, &device) == ESP_OK) return true;
  spi_bus_free(SPI2_HOST);
  device = nullptr;
  return false;
}

void closePin() {
  spi_bus_remove_device(device);
  device = nullptr;
  spi_bus_free(SPI2_HOST);
  gpio_reset_pin(gpio_num_t(usedPin));
}

}  // namespace

void wait() {
  if (!sending) return;
  spi_transaction_t* done = nullptr;
  spi_device_get_trans_result(device, &done, portMAX_DELAY);
  sending = false;
}

void use(uint8_t pin, uint16_t leds, tree::ColorOrder order) {
  if (buffer[0] == nullptr) {
    makeCodes();
    for (uint8_t*& b : buffer) {
      b = static_cast<uint8_t*>(heap_caps_calloc(1, kBufferBytes, MALLOC_CAP_DMA));
      if (b == nullptr) {
        Serial.println("No memory for the LED string");
        return;
      }
    }
  }
  if (leds > tree::kMaxLeds) leds = tree::kMaxLeds;
  place = tree::orderOffsets(order);
  usedLeds = leds;

  // LEDs keep their last colour as long as they have power, also those beyond the end of a
  // string that has just been made shorter. So all that could be there go dark first.
  if (int8_t(pin) != usedPin) {
    if (device != nullptr) {
      send(nullptr, tree::kMaxLeds);
      wait();
      closePin();
    }
    if (!openPin(pin)) {
      Serial.printf("The LED string cannot use GPIO %u\n", unsigned(pin));
      usedPin = -1;
      return;
    }
    usedPin = int8_t(pin);
  }
  send(nullptr, tree::kMaxLeds);
}

void show(const uint8_t* rgb) { send(rgb, usedLeds); }

}  // namespace led
