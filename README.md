<div align="center">

<img src="docs/logo.svg" width="112" alt="Luminance logo">

# Luminance

**Your Christmas tree, mapped light by light.**

ESP32 firmware and a phone app for an ordinary string of WS2812B LEDs. The app photographs the
tree and works out where every LED hangs. After that, light moves over the tree as over a
screen: rings rise, spirals wind round it, snow falls from the top.

[![ESP32](https://img.shields.io/badge/ESP32-classic%2C%204%20MB-ffb43c?logo=espressif&logoColor=white)](#hardware)
[![LEDs](https://img.shields.io/badge/LEDs-up%20to%20600%20%C3%97%20WS2812B-ffb43c)](#hardware)
[![Effects](https://img.shields.io/badge/effects-23-ffb43c)](#the-effects)
[![Android](https://img.shields.io/badge/app-Android%207%2B-ffb43c?logo=android&logoColor=white)](client/README.md)
[![.NET MAUI](https://img.shields.io/badge/.NET%20MAUI-11-ffb43c?logo=dotnet&logoColor=white)](client/README.md)
[![PlatformIO](https://img.shields.io/badge/build-PlatformIO-ffb43c?logo=platformio&logoColor=white)](controller/Firmware/platformio.ini)
[![C++17](https://img.shields.io/badge/C%2B%2B-17-ffb43c?logo=cplusplus&logoColor=white)](controller/Firmware/lib/tree)
[![Tests](https://img.shields.io/badge/tests-run%20on%20the%20PC-ffb43c)](#development)
[![Languages](https://img.shields.io/badge/app%20and%20page-English%20%7C%20Ukrainian-ffb43c)](#features)
[![WLED app](https://img.shields.io/badge/works%20with-WLED%20app-ffb43c)](#features)

[Features](#features) •
[How it works](#how-it-works) •
[Effects](#the-effects) •
[Hardware](#hardware) •
[Getting started](#getting-started) •
[Repository](#repository-layout)

</div>

<br>

<p align="center">
  <img src="docs/preview.webp" width="840" alt="Three trees side by side, each with 500 LEDs. Candy cane, rainbow spiral and double helix change to a heart, snowfall and rising rings, and then to fire, a flag and lava">
  <br>
  <sub>Nine of the 23 effects on a simulated tree with 500 LEDs, scanned and drawn by the app's own code.</sub>
</p>

> [!NOTE]
> **Version 0.2 has not seen a real tree yet.** The firmware has run in the ESP32 emulator, which has
> neither Wi-Fi nor LEDs, the app on a virtual Android phone, and the scan with a simulated tree and
> camera. Nothing has been tried on a real board, LED string or phone so far. Start with the board on
> the desk and a few LEDs, in the order given in [the plan](docs/plan.md#7-first-start-with-hardware).

## Features

- **Every LED in its place.** Wind the string round the tree as it comes. Photos from three or
  four sides are enough for the app to find the position of each LED in space, in the simulation
  to about a centimetre.
- **Effects that know the tree.** 23 effects and 15 palettes are calculated from the positions of
  the LEDs, not from their order on the wire, 50 times a second on the controller. A heart, a
  snowflake or a text of your own appears on the front of the tree.
- **Your own pictures.** Draw with a finger, and the tree follows it at once. Or take a photo or an
  animated GIF, and the app turns it into points of light. The controller stores up to 16 pictures
  or short films and shows them without the app.
- **The preview is your tree.** The app plays every effect on the tree you have scanned, and each
  slider shows at once what it does.
- **Runs without the phone.** Once set up, the controller plays by itself: favourites take turns,
  and a timer switches the tree on and off.
- **Set up like WLED.** The controller opens its own Wi-Fi network, the phone shows the page by
  itself, and a wrong password is reported at once. Without any home network the tree works too.
- **One page for the rest.** Effects, timer, LED string, Wi-Fi and updates are also on the
  controller's own web page, for every phone and computer in the house. Only the scan and the
  drawing need the app.
- **Within the power supply.** The current of every picture is estimated, and the tree is dimmed
  before it needs more than the limit you set.
- **Safe updates.** New firmware arrives over Wi-Fi. If it crashes three times in a row at its
  start, the controller goes back to the previous one by itself.
- **English and Ukrainian.** The app and the page speak both.
- **In the WLED app.** The tree shows up there next to your other lights, with an on/off switch, a
  brightness slider and a colour.
- **Try it without a tree.** The app contains a simulated tree with a simulated camera, for the
  scan, the map, all effects and settings.
- **Tested on the PC.** More than 300 tests cover the colour code, the geometry, every effect, your
  own pictures, the set-up and the power limit. None of them needs hardware.

## How it works

The controller knows the order of the LEDs on the wire, but not where they hang. The phone finds
out:

<p align="center">
  <img src="docs/scan.webp" alt="Four pictures of the same tree. 1, Photograph: a photo of the tree in which every LED is red, green or blue; ten LEDs are marked. 2, Recognise: the twelve colours of each marked LED, cut out of twelve photos, with its number beside them. 3, Locate: the map with the places of all 500 LEDs. 4, Play: red and white stripes wind round the tree">
  <br>
  <sub>A scan in the simulator. Orange points on the map were seen from one side only, red ones from none.</sub>
</p>

1. **Photograph.** From each side the phone takes 16 photos: one in the dark, one each in red,
   green and blue to learn how this camera sees the colours, and twelve in which every LED shows a
   series of colours of its own.
2. **Recognise.** The series are words of the
   [ternary Golay code](https://en.wikipedia.org/wiki/Ternary_Golay_code). Any two of them differ in
   at least six of the twelve colours. A colour that was misread is therefore corrected and does
   not turn one LED into another.
3. **Locate.** The places of the camera and of all LEDs are calculated together, so that the photos
   of all sides agree. LEDs that no photo shows are placed between their neighbours on the string.
   They are marked on the map and can be corrected by hand.
4. **Play.** The controller stores the map and draws every effect in space. A ring stays a ring,
   however the string is wound.

On a simulated tree of 1.8 m, four sides are enough to recognise 494 of 500 LEDs. Their positions
are typically 1.0 cm off, and 90 % of them less than 2.9 cm. That is enough for every effect. If you
like it more exact, add up to four more sides.

During a scan the lights change at most five times a second, because faster flashing can be
dangerous for people with photosensitive epilepsy. The app says so before it begins.

[The plan](docs/plan.md) explains the decisions and their reasons, [the protocol](docs/protocol.md)
what the app and the controller say to each other.

### The app and the page

<p align="center">
  <img src="docs/app.webp" alt="Five phone screens side by side: the tree with its effect and the list of effects, a gift box drawn on squared paper with the tree beside it, a scan in progress, the map with the places of the LEDs, and the web page of the controller">
  <br>
  <sub>The app: tree and effects, a picture of your own, a scan, the map. On the right the controller's own
  web page, which needs no app.</sub>
</p>

## The effects

<p align="center">
  <img src="docs/effects.webp" alt="All 23 effects, each on the same tree, in the groups Colours, Turning, Moving, Pictures, Nature and Sparkle, and the 15 palettes as strips of colour">
</p>

| Group | |
|---|---|
| Colours | *One colour*, breathing if you like. A *Gradient* up, round or across the tree. A *Flag* of two or three stripes with waves in it. |
| Turning | The stripes of a *Candy cane*, a *Rainbow spiral*, a *Double helix* with one strand climbing and one sinking, the beam of a *Lighthouse*. |
| Moving | *Colour waves*, a *Colour wipe*, *Rising rings*, *Ripples* that start anywhere on the tree, and a *Sweeping plane* that cuts through it at a new angle each time. |
| Nature | *Snowfall*, a *Meteor shower*, *Fire*, *Aurora* and *Lava*. |
| Sparkle | *Twinkle*, *Glitter* and *Fireworks*. |
| Pictures | A *Picture*: heart, star, snowflake, tree, smiley or bell. A *Text* of your own, in Latin or Cyrillic letters. *Own pictures*, still or moving, up to 16 of them. All three can be set so that they are legible from every side of the tree. |

Every effect has its own sliders, for speed, colours, width or the number of turns.

## Hardware

| Part | |
|---|---|
| Board | ESP32 dev board (classic ESP32, 4 MB flash) |
| LEDs | WS2812B, 5 V, one string of up to 600 LEDs, data on **GPIO 22** through a resistor of about 330 Ω |
| Power supply | 5 V. The limit is 3 A at first; set it to what your supply delivers |
| Capacitor | About 1000 µF across the supply, close to the string |
| Level shifter | 74AHCT125, only if the first LEDs flicker |
| Phone | Android 7 or later, with a camera that keeps its settings. The [camera test](client/CameraTest/README.md) checks that |

The number of LEDs, the order of their colours, the data pin and the limit are set in the app or on
the page. 500 LEDs in full white would take 25 to 30 A, which no tree needs. Even so, a long string
has to be fed with 5 V at several places, each feed with a fuse. The
[firmware README](controller/Firmware/README.md#wiring) describes the wiring.

## Getting started

Each [release](https://github.com/BohdanRomaniuk/Luminance/releases) contains the finished files for
the controller and for the phone, and says what each of them is for. If there is no release yet, or if
you want to change something, build both parts from source as described here. The app can be
[tried without a controller](#try-it-without-a-tree).

### The controller

You need git and Python 3.10 or later; everything else is downloaded and pinned by the build.

```sh
git clone https://github.com/BohdanRomaniuk/Luminance.git
cd Luminance/controller/Firmware
python build.py --test --upload        # run the tests, build, flash over USB
```

A board that runs WLED needs no cable: `python build.py --over-wled <address>`. Later updates go
over Wi-Fi as well, with `--ota <address>` or on the page.

### The app

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download) and the Android SDK with platform 37.

```sh
cd Luminance/client
dotnet workload install maui-android
dotnet publish src/Luminance.App -c Release -f net11.0-android
```

The file that ends in `-Signed.apk` in `src/Luminance.App/bin/Release/net11.0-android/publish` is the
app. Copy it to the phone and open it there. An older Luminance app has to be uninstalled first.

### The tree

1. Connect the string and switch on the supply. The LEDs show red and white stripes in a gentle
   turn.
2. In the app, press **Add my tree** and **Connect to the controller**. Choose your home network and
   enter its password.
3. Enter the number of LEDs and the current of the power supply. **Test it on the tree** lights the
   first LED red, the second green, the third blue and the last one white.
4. Make the room dark and press **Scan the tree**. Hold the phone still for about ten seconds, go a
   quarter round the tree, and repeat it from every side you can reach.
5. Choose an effect.

Without the app: join the Wi-Fi network **Luminance-XXXX** with any phone. The page opens by itself,
or go to <http://4.3.2.1>. The controller uses 2.4 GHz networks only.

### Try it without a tree

**Try it without a tree** on the first page of the app opens a simulated tree with 300 LEDs. It can
be scanned and lit like a real one. On a computer, the same scan runs without any phone:

```sh
cd Luminance/client
dotnet run -c Release --project tools/Luminance.Lab -- demo 300 4      # 300 LEDs, four sides
```

## Repository layout

| Folder | |
|---|---|
| [`controller/Firmware/`](controller/Firmware/README.md) | The firmware: the logic and all effects in plain C++ with their tests, the web page, the build. |
| [`client/`](client/README.md) | The app: `src/` with the shared parts and the Android pages, `tests/`, and `tools/Luminance.Lab` for scans on the computer. |
| [`client/CameraTest/`](client/CameraTest/README.md) | A small app that checks whether the camera of a phone keeps its settings, which the scan depends on. |
| [`shared/`](shared) | The expected colours of every effect, and the example of an own picture. The tests of both sides compare with them, so that the preview shows what the tree does. |
| [`docs/`](docs) | [The plan](docs/plan.md), [the protocol](docs/protocol.md), [architecture, decisions, algorithms and releases](docs/development), the logo with [all its options](docs/logo-options), and the pictures in this README. |
| [`obsolete/`](obsolete) | The sketch the project began with: patterns for a string without positions. |
| [`experiments/`](experiments/README.md) | The first experiments for the app: a camera view and two searches for a colour code. |

The experiments and the sketch `controller/Luminance`, which tried the Wi-Fi set-up of the controller,
date from 2022 and are kept as they were.

## Development

```sh
cd controller/Firmware
python build.py --test                       # the logic of the firmware and every effect
python build.py --monitor                    # what the controller reports over USB
```

```sh
cd client
dotnet test tests/Luminance.Core.Tests       # colour code, image analysis, geometry, effects
dotnet test tests/Luminance.Device.Tests     # connection and scan
dotnet test tests/Luminance.ViewModels.Tests # what the pages do, in both languages
```

The compiler, the SDK and all packages of the firmware are pinned, so a build next year gives the
same firmware. Firmware and app share one version, which is written in
[`version.txt`](version.txt). GitHub builds and tests every pull request and publishes the releases;
[Versions and releases](docs/development/releases.md) describes how.

An iPhone version needs its own code for the camera, the Wi-Fi, the drawing surface and the reading of
photos. Everything else in `client/src` is shared already.

## Acknowledgements

- [WLED](https://github.com/wled/WLED): the model for the set-up, and the interface that lets its app
  control the tree.
- [Scalium](https://github.com/BohdanRomaniuk/Scalium), the staircase lighting from which the network
  part of the firmware and its build come.
- [FastLED](https://github.com/FastLED/FastLED): the *Rainbow* and *Party* palettes.
- [pioarduino](https://github.com/pioarduino/platform-espressif32) and
  [PlatformIO](https://platformio.org), which build the firmware.
