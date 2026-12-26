// Luminance: lights for a Christmas tree that know where each LED hangs. For an ESP32 and a
// string of WS2812B.
//
// This file is the lights task. It only connects hardware to logic: hand the clock and the
// wishes of the user to the engine, send the picture the engine draws to the LEDs. All
// decisions are made in lib/tree, which has no hardware in it and is covered by the tests in
// test/.
//
// Wi-Fi, the page and the app are served by network.cpp and web.cpp and run separately, see
// shared.h.

#include <Arduino.h>

#include <ctime>

#include "boot_guard.h"
#include "config.h"
#include "led_output.h"
#include "network.h"
#include "shared.h"
#include "storage.h"
#include "tree/engine.h"

namespace {

// A clock reading before this (14 November 2023) means the clock has not been set.
constexpr time_t kEarliestValidTime = 1700000000;
constexpr uint32_t kStatusEveryMs = 200;

tree::Engine* engine = nullptr;
uint8_t picture[size_t(tree::kMaxLeds) * 3];
uint32_t seenVersion = 0;
FileData layout;   // kept, because it is needed again when the number of LEDs changes
FilmFile film;     // the user's own picture that is shown now; the engine looks into these bytes
Drawing drawing;   // the same for one that is just being drawn

uint32_t nextFrameMs = 0;
uint32_t framesInSecond = 0, secondStartMs = 0;
uint8_t fps = 0;

uint16_t leds() { return uint16_t(engine->settings().get(tree::Setting::Leds)); }

void useLayout() {
  if (layout.length > 0 && engine->loadMap(layout.data.get(), layout.length) == tree::MapError::None) return;
  engine->guessMap();
}

// The pictures of the user are read by the network task, which has the flash memory to itself. Here
// they are asked for when they are needed, and let go of when they are not: they are large.
void useFilms(uint32_t nowMs) {
  Drawing drawn;
  if (shared.takeDrawing(drawn)) {
    engine->showDrawing(tree::Film(drawn.file.data.get()), nowMs, drawn.forMs);
    drawing = std::move(drawn);
  } else if (drawing.file.length > 0 && engine->state().overlay != tree::Overlay::Drawing) {
    drawing = Drawing();
  }

  static int8_t wanted = -1;
  if (engine->filmWanted() != wanted) shared.orderFilm(wanted = engine->filmWanted());
  FilmFile given;
  const bool isNew = shared.takeFilm(given);
  if (!isNew && (wanted >= 0 || film.slot < 0)) return;
  if (given.slot != wanted) given = FilmFile();  // no longer needed
  engine->setFilm(given.slot < 0 ? tree::Film() : tree::Film(given.file.length > 0 ? given.file.data.get() : tree::kSampleFilm));
  film = std::move(given);
}

// Take over what the user has changed.
void useChoices(uint32_t nowMs) {
  seenVersion = shared.version();
  const Choices choices = shared.choices();
  const tree::Settings before = engine->settings();
  for (uint8_t i = 0; i < tree::kEffectCount; ++i) {
    for (uint8_t p = 0; p < tree::kMaxParams; ++p) {
      engine->setParam(tree::EffectId(i), p, choices.params[i].value[p]);
    }
  }
  engine->setText(choices.text);
  engine->apply(choices.settings, nowMs);

  const auto changed = [&](tree::Setting setting) { return choices.settings.get(setting) != before.get(setting); };
  if (changed(tree::Setting::Leds)) useLayout();
  if (changed(tree::Setting::Leds) || changed(tree::Setting::PinLed) || changed(tree::Setting::ColorOrder)) {
    led::use(uint8_t(choices.settings.get(tree::Setting::PinLed)), leds(),
             tree::ColorOrder(choices.settings.get(tree::Setting::ColorOrder)));
  }
}

// Minutes since local midnight, -1 while the time is not known. Worked out only when the
// second changes: applying the time zone rule takes a moment.
int16_t localMinute() {
  static time_t lastNow = 0;
  static int16_t minute = -1;
  const time_t now = time(nullptr);
  if (now < kEarliestValidTime) return -1;
  if (now != lastNow) {
    lastNow = now;
    struct tm local;
    localtime_r(&now, &local);
    minute = int16_t(local.tm_hour * 60 + local.tm_min);
  }
  return minute;
}

void send(bool waitUntilShown) {
  led::show(picture);
  if (waitUntilShown) led::wait();
  shared.setPicture(picture, leds());
  ++framesInSecond;
}

void reportStatus(uint32_t nowMs) {
  static uint32_t lastMs = 0;
  if (nowMs - secondStartMs >= 1000) {
    fps = uint8_t(framesInSecond * 1000u / (nowMs - secondStartMs));
    framesInSecond = 0;
    secondStartMs = nowMs;
  }
  if (lastMs != 0 && nowMs - lastMs < kStatusEveryMs) return;
  lastMs = nowMs;
  Status status;
  status.uptimeS = uint32_t(esp_timer_get_time() / 1000000);
  status.engine = engine->state();
  status.layoutId = engine->map().id();
  status.layoutDims = engine->map().shape().dims;
  status.fps = fps;
  shared.setStatus(status);
}

}  // namespace

void setup() {
  Serial.setTxBufferSize(1024);  // so that writing a line never holds up the lights
  Serial.begin(115200);
  Serial.printf("\nLuminance %s, built %s %s\n", LUMINANCE_VERSION, __DATE__, __TIME__);
  bootguard::begin();

  storage::begin();
  setenv("TZ", storage::timeZone().c_str(), 1);
  tzset();

  static Choices choices;
  storage::load(choices);
  shared.begin(choices);

  engine = new tree::Engine();
  layout = storage::layout();
  engine->apply(choices.settings, 0);
  useLayout();
  led::use(uint8_t(choices.settings.get(tree::Setting::PinLed)), leds(),
           tree::ColorOrder(choices.settings.get(tree::Setting::ColorOrder)));
  useChoices(0);
  Serial.printf("%u LEDs on GPIO %ld, %s\n", unsigned(leds()), long(choices.settings.get(tree::Setting::PinLed)),
                engine->map().id() != 0 ? "with a map" : "not scanned yet");

  network::start();
  nextFrameMs = secondStartMs = millis();

  // If this task ever hangs, restart the controller instead of leaving the tree dark.
  enableLoopWDT();
}

void loop() {
  const uint32_t nowMs = millis();

  if (shared.version() != seenVersion) useChoices(nowMs);
  FileData file;
  if (shared.takeLayout(file)) {
    layout = std::move(file);
    useLayout();
  }
  ShowRequest request;
  if (shared.takeShow(request)) engine->showOverlay(request.overlay, request.led, nowMs, request.forMs);
  useFilms(nowMs);

  if (scan.tick(nowMs)) {
    // Scan mode: only the pictures the phone asks for.
    if (scan.draw(picture)) {
      send(true);
      scan.shown(micros());
    }
    nextFrameMs = nowMs;
  } else {
    tree::EngineInput input;
    input.nowMs = nowMs;
    input.localMinute = localMinute();
    if (engine->tick(input)) shared.adopt(engine->settings(), seenVersion);

    if (int32_t(nowMs - nextFrameMs) >= 0) {
      nextFrameMs += config::kFrameMs;
      if (int32_t(nowMs - nextFrameMs) >= 0) nextFrameMs = nowMs + config::kFrameMs;  // too far behind
      engine->draw(nowMs, picture);
      send(false);
    }
  }

  reportStatus(nowMs);
  bootguard::poll(nowMs);
  delay(1);
}
