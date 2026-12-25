# Architecture

This document describes the parts of Luminance: what each of them is responsible for, what it must not
know, how data passes between them, and which places a typical change touches. The aim, the order of the
work and the verification are described in [`plan.md`](../plan.md), the requests and files that pass
between phone and controller in [`protocol.md`](../protocol.md). The reasons for the choices are in
[`decisions.md`](decisions.md), the calculations in [`algorithms.md`](algorithms.md). How GitHub builds
and publishes both programs is described in [`releases.md`](releases.md).

## 1. Division of the work

| Part | Is responsible for | Boundary |
|---|---|---|
| Phone, `client` | The photographs of a scan, the number and the position of every LED, the controls, the preview | Holds nothing that the tree needs while it shines |
| Controller, `controller/Firmware` | The stored map, settings and pictures, the colour of every LED 50 times a second, the limit of the current | Does not know how a map came about. A picture of the scan is two bits for each LED; photographs and colour code exist only on the phone |
| LED string | The light | Reports nothing back. Without a map the controller knows only the order of the LEDs |

Three rules follow from this division:

1. **The controller owns the state.** The application remembers which trees it knows (`KnownTree`:
   identity, name, host name, last address) and keeps the photographs of the last scan. Everything else
   it reads from the controller. The number `rev` in the status rises with every change, and a client
   that sees a number it did not cause reads settings, effects and pictures again. Several phones, the
   web page of the controller and the WLED application can therefore be used side by side.
2. **Positions and patterns are separate.** The map says where an LED hangs, an effect says which colour
   a place has. An effect uses the number of an LED only as a source of chance, and a picture of the
   user's own is a raster that knows nothing of LEDs. A new scan changes no effect, and a new effect
   needs no new scan.
3. **Decisions are separate from hardware.** In both programs everything that can be decided without a
   board or a phone lives in a library that is tested on the computer.

## 2. Firmware

### 2.1 Logic and hardware

`lib/tree` contains every decision and every calculation. It includes only the standard library of C++,
receives the time and the state of the hardware as arguments, and is tested on the computer (`test/`).
The files in `src` connect it to the hardware:

| Question | Decided in `lib/tree/src/tree` | Carried out in `src` |
|---|---|---|
| Which colour does every LED have now? | `engine`, `effects`, `led_map`, `film` | `main.cpp` |
| Which bytes does the string receive, and how much current may it draw? | `renderer` | `led_output.cpp` |
| When is a picture of the scan shown and confirmed? | `scan` | `main.cpp`, `wled_app.cpp` |
| Which network is opened, joined or left? | `wifi_rules` | `network.cpp`, `radio.cpp` |
| Has a new firmware failed? | `boot_guard` | `boot_guard.cpp` |
| May this request change something? | `request_guard` | `web.cpp`, `wled_app.cpp` |
| Which settings exist, and within which limits? | `settings` | `storage.cpp`, `web.cpp` |

A new decision belongs in `lib/tree`, together with a test. Only `radio.cpp` calls the Wi-Fi driver and
only `led_output.cpp` drives the string, so these two are the only files that an emulator without radio
and LEDs has to replace.

### 2.2 Two tasks

| Task | Processor core | Duties |
|---|---|---|
| Lights: `setup()` and `loop()` in `main.cpp` | 1 | Take over choices, draw a picture every 20 ms (`kFrameMs`), show the pictures of a scan |
| Network: `task()` in `network.cpp` | 0, where the Wi-Fi driver runs as well | Wi-Fi, web server, WebSocket, button, and all access to the flash memory after the start |

The lights never wait for the network. The two tasks meet only in `shared` (`src/shared.h`) and exchange
copies there under a lock:

- `change(edit)` alters what the user has chosen (`Choices`: settings, parameters of the effects, text).
  It raises `version()`, which the interface reports as `rev`, and marks the choices as unsaved. The
  lights task sees the new number and takes a copy.
- Boxes hand a map, a drawing, a film or a request to show something to the lights task. Each content is
  taken once, and only the last one counts.
- `orderFilm()` works in the other direction: the lights task names the picture it needs, and the
  network task reads it from the flash memory.
- `adopt()` takes over what the timer or the favourites (effects that take turns) have switched, unless
  the user has changed something meanwhile. It is not stored: after a power cut the timer decides anew.
- `setStatus()` and `setPicture()` leave copies of the state and of the last picture for the interface.

The only other object that both tasks use is `scan`, which has its own rules in `tree/scan.h`.

Before a large block of memory is allocated, `roomInMemory()` has to agree. It leaves 24 KB to the
network. How much is free is told by `freeMemory()`, which counts only memory that can be addressed by
bytes; `ESP.getFreeHeap()` includes a part that holds only whole words of 32 bits.

### 2.3 The way of a picture to the LEDs

1. `Engine::tick` lets the timer and the favourites act.
2. `Engine::draw` advances the clocks of the effects. `Renderer` calculates the colour of every LED at
   full brightness, blends it with that of the previous effect if necessary, applies the brightness and
   rounds to bytes.
3. `PowerLimiter` estimates the current of the finished picture and dims it if it exceeds the supply.
4. `led::show` arranges the colours in the order of the string and translates every bit into a pulse of
   three SPI bits. The SPI unit then sends the buffer by direct memory access while the next picture is
   written into a second buffer.

During a scan steps 1 to 3 rest. `Scan::draw` provides the picture the phone has asked for, `led::wait`
waits until the string has received it, and `Scan::shown` notes the time for the answer.

### 2.4 What is stored, and when

| Content | Place | Written |
|---|---|---|
| Settings, parameters of the effects, text | NVS | Two seconds after the last change (`kSaveAfterMs`), not during a scan |
| Home network | NVS | After the connection has succeeded for the first time |
| Name, time zone, password of the own network | NVS | At once |
| Map; own pictures | LittleFS: `/layout`; `/film0` to `/film15` | On arrival |
| Record of crashes (`boot_guard.cpp`) | RTC memory, which survives a restart but not a power cut | At the start, and after 30 seconds |

Everything except the record of crashes is read and written by `storage.cpp` alone. It does not write
defaults, so that a later version can change them, and it keeps the defaults of parameters that a later
version adds at the end of an effect. A map or picture is written under a second name, read back and
then renamed, so that a power cut leaves the previous file intact. Drawings and pictures of a scan exist
only in memory.

### 2.5 Start, update and return to the previous version

`setup()` asks the boot guard before anything that could fail. The guard counts the crashes, among them
those that a watchdog has ended. A run of 30 seconds, an ordinary restart and a drop of the supply
voltage reset the count. At the third crash in a row the controller starts the firmware in the other
slot, provided that it is intact. A watchdog also restarts the controller if the lights task hangs.

An update (`POST /update`) goes into the slot that is not running. The controller changes to it only
when the file has arrived completely and passed the check of the chip; the present firmware stays in its
slot as the previous version. `partitions.csv` is the layout of WLED for 4 MB, so that a change between
WLED and Luminance is possible over Wi-Fi.

### 2.6 Web server and its limits

`web.cpp` uses the `WebServer` of the Arduino core through its own class `Server`, which relies on inner
members of the library. This is one reason why the version of the core is pinned.

- One connection is served at a time. Phones and browsers open spare connections on which they say
  nothing. Up to four of them step aside until they speak, each for at most five seconds. Six further
  connections can wait, which is the most the network library can hold.
- A handler in `web.cpp` begins with `mayRead()` or `mayChange()`. They check the host, and for a change
  also the header `X-Requested-With`. An upload is checked in the same way before its first byte is
  accepted (`changeAllowed()`).
- The library discards all headers that were not named in advance. A new header has to be entered in
  `web::begin()` or in `wledapp::kHeaders`; there is room for eight.
- A map and a drawing are collected in memory, films and firmware pass to the flash memory in pieces.

`wled_app.cpp` adds the part of the WLED interface that its application needs, and the WebSocket `/ws`.
On this connection text messages belong to WLED and binary messages to the scan.

`web_page.h` holds the whole web page and loads nothing from the internet, because it also has to work
in the controller's own network. It repeats two calculations of the application: the preparation of a
photo (`filmPoints()`, as in `FilmMaker`) and the map that is guessed without a scan (`guessSpots()`, as
in `LedMap`). No test compares them, so a change there has to be made here as well.

### 2.7 Wi-Fi

Every 25 ms `network.cpp` tells `WifiRules` what the radio reports and receives orders for both
networks, the controller's own and that of the house. All conditions and most of the times, for example
how long the home network has to be missing before the own one opens, are found in `tree/wifi_rules`.
Two properties of the Arduino library have to be known:

- It joins the first router with the wanted name that it finds. `radio.cpp` therefore asks for a search
  of all channels, after which the strongest one is chosen.
- Automatic reconnection is switched off, because the rules decide about it. After the very first failed
  attempt the library nevertheless tries once more by itself. The driver then refuses the attempt of the
  firmware, which does no harm.

## 3. Application

| Project in `client/src` | Contains | Must not know |
|---|---|---|
| `Luminance.Core` | Colour code, image analysis, geometry, map, effects, own pictures, drawing of the preview, simulated tree and camera | Phone, screen and network. It refers to no package |
| `Luminance.Device` | Connection to the controller, course of a scan, simulated controller | Pages, Android |
| `Luminance.ViewModels` | What every page shows and does, all texts | MAUI, Android |
| `Luminance.App` | Pages, controls, and what Android does in its own way (`Platforms/Android`) | Rules that can be tested without a phone: they belong one project lower |

Each project refers only to the one above it. `client/tools/Luminance.Lab` uses the first two for scans
on the computer.

Everything that needs a phone or a controller stands behind an interface:

| Interface | Real | Simulated |
|---|---|---|
| `IController`, `IScanLink` (`Luminance.Device`) | `HttpController`, `SocketScanLink` | `DemoController`, `DemoScanLink` |
| `IPhotoSource` (`Luminance.Device`) | `LockedCamera` | `DemoCamera`, with `VirtualTree` and `VirtualCamera` from `Luminance.Core` |
| `INetwork`, `ITreeStore` (`Luminance.ViewModels`) | `AndroidNetwork`, `TreeStore` | Only in the tests |

*Try it without a tree*, the tests and `Luminance.Lab` therefore run through the same code as a real
scan, with calculated photographs of a tree whose LEDs are at known places.

**iPhone.** A version for iOS needs `net11.0-ios` as a further target in `Luminance.App.csproj` and, in
a folder `Platforms/iOS`, its own `PhoneServices`. This class creates the network (`INetwork`) and the
camera (`ILockedCamera`, which also needs the posture of the phone), reads photographs, and registers
the handler of `PixelView`, the surface for everything the application paints. All else is shared.

## 4. How data flows

- **First set-up** (`SetupViewModel`; `network.cpp`). A controller without a home network opens its own
  network without a password. The application joins it and sends the time zone and the details of the
  home network. The controller tries them while its own network stays open, and stores them if they
  work. The application asks for the outcome every second, returns to the home network and remembers the
  tree.
- **Scan** (`ScanViewModel`, `Scanner`, `ScanSession`; `scan`). `POST /api/scan` darkens the tree. The
  application loads all 16 pictures over the WebSocket and then only names the one to be shown. For
  every view it takes 16 photographs, `ViewReader` assigns the LEDs, and `MapBuilder` calculates the map
  from all views so far. Between the views the LEDs already found light up green and the others red. At
  the end the map travels as a file (`POST /api/layout`). Its page (`MapViewModel`) offers a rising band
  of light as a test, and single LEDs can be corrected there.
- **Showing an effect** (`EffectViewModel`, `TreePicture`; `Engine`). A slider changes the preview at
  once. `LatestOnly` sends the newest value as soon as the previous request has been answered. The phone
  calculates the preview with a clock of its own, so it shows the same effect as the tree, but not the
  same moment.
- **Own pictures** (`SketchViewModel`, `FilmMaker`, `FilmShelf`; `film`). While somebody draws, the
  newest state is sent with `POST /api/drawing` and kept only in memory. *Save* stores the picture with
  `POST /api/film`. The lights task orders it when the effect *Own pictures* is shown, and the
  application recognises by the checksum a picture it has already read.
- **Update** (`build.py` or the web page; `web.cpp`). The file comes from a release or from a build of
  one's own. The application shows the version of the firmware but cannot install one.

## 5. Files that keep both sides equal

| File | Ensures | Written by |
|---|---|---|
| `shared/effects.txt`, `shared/effects.lmap` | Preview and controller calculate the same colours | `LUMINANCE_WRITE_GOLDEN=1 python build.py --test` in `controller/Firmware` |
| `shared/sample.film` | Both sides have the same example and the same film format | By hand, together with the bytes in `film_sample.cpp`; there is no script for it |
| `client/tests/Luminance.Device.Tests/Answers` | The application understands what the firmware answers, and both have the same effects, parameters and palettes | Recorded answers of the firmware. After a change of an answer the file has to be replaced |
| `client/tests/Luminance.Core.Tests/Code/vectors.txt` | The colour code stays the same | Results of the program with which the code was designed, see [`algorithms.md`](algorithms.md#1-the-colour-code) |

## 6. Where to change what

Paths without a folder are found in `controller/Firmware` (C++) and `client/src` (C#).

**An effect.** The number of an effect is stored as a setting, so a new one is added at the end.

1. Firmware: `EffectId` in `effects.h`; parameters, `prepare…`, the function for the colour, the line in
   `kInfo` and one line in each of the two switches in `effects.cpp`. The three rules at its head apply.
   Then the ranges of `effect` and `favourites` in `settings.h`; the compiler asks for them.
2. Application: a class in `Scenes.cs` that calculates the same, and a line in `EffectList.cs`. The
   list, the controls for the parameters and the preview follow by themselves.
3. Texts: `Ukrainian.cs` and the dictionary `UK` in `web_page.h`.
4. Write `shared/effects.txt` anew, look at the difference in git, and bring
   `Luminance.Device.Tests/Answers/effects.json` up to date. The tests of both sides then have to pass.
   The README of the repository and that of the firmware list the effects.

**A setting.** One line in `TREE_SETTINGS` (`settings.h`) stores it, limits it and offers it in
`/api/settings`. It takes effect in `Engine`, or in `useChoices()` in `main.cpp`. For the web page add
it to `FIELDS` in `web_page.h`; for the application to `SettingsViewModel.cs`, `SettingsPage.xaml`, and
`Table` in `DemoController.cs`.

**A request.** Write a handler in `web.cpp`, beginning with `mayRead()` or `mayChange()` (for an upload
use `receive()` and `received()`), and enter it in `web::begin()`. What concerns the lights passes
through `shared`. On the other side extend `IController` with its implementations `HttpController`,
`DemoController` and, in the tests of the view models, `Wire` (`Fakes.cs`); new answers are described in
`Answers.cs`. Add the request to [`protocol.md`](../protocol.md).

**A text.** English stands where it is used: `Text.Of("…")` in C#, `{app:T '…'}` in XAML. The
translation belongs in `Ukrainian.cs`, and `TextTests` fails if one is missing or left over. The web
page works in the same way with the dictionary `UK`. No test guards it; a missing text shows English.

**The version.** `version.txt` in the root folder, for both programs. `build.py`, `extra_script.py` and
`Luminance.App.csproj` read it. `kApiVersion` in `web.cpp` is the version of the interface. The
application reads it but does not yet compare it.
