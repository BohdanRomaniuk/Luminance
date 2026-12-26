# Luminance controller firmware

Firmware for an ESP32 and a string of WS2812B LEDs on a Christmas tree. It knows where each LED
hangs, once the phone application has photographed the tree, and draws its effects in space: a
band of light climbs the tree evenly, a helix winds round it, snow falls from the top.

- **23 effects and 15 palettes**, 50 pictures per second, each effect with its own sliders.
- **16 places for pictures of your own**, still or moving, sent by the application or by the page.
- **A map of the tree** with the position of every LED, sent by the application and kept through
  a power cut. Without a map the firmware assumes an even winding round a cone, so the tree is
  presentable from the first minute.
- **Set-up like WLED**: the controller opens its own Wi-Fi network, the phone shows the page by
  itself, a wrong password is reported at once.
- **One web page** for everything except the scan and the drawing: effects, brightness, timer, Wi-Fi,
  firmware updates. In English and Ukrainian.
- **A limit for the power supply**, always active.
- Works with the **WLED application** and with programs that speak its JSON interface.

What the controller and the application say to each other is described in
[`docs/protocol.md`](../../docs/protocol.md).

## State of the project

The logic is covered by tests on the PC. The firmware has also run in Espressif's ESP32 emulator,
where every request of the web interface, the scan, updates and the page were tried. The emulator
has neither Wi-Fi nor a string of LEDs. `src/led_output.cpp` was therefore replaced there and has
only been compiled so far. `src/radio.cpp` has run, but with an imitation of the radio's driver.
**Nothing has run on a real board yet.** The first start should happen with the board on the desk
and a few LEDs, following the steps below.

## Wiring

| ESP32 | Goes to |
|---|---|
| GPIO 22 | Data input of the string (`DIN`), through a resistor of about 330 Ω close to the string |
| GND | Ground of the string **and** of the power supply |
| 5V / VIN | +5 V of the power supply |

- The ESP32 sends 3.3 V, and WS2812B formally want more. With a short wire this usually works. If
  the first LEDs flicker, put a level shifter (74AHCT125) in between.
- A capacitor of about 1000 µF across the supply, close to the string, absorbs the surge when it is
  switched on.
- A long string needs 5 V at several places: at both ends of every 100 LEDs, or every 50 LEDs if
  its wire is thin. Otherwise the far LEDs turn reddish.
- Another data pin can be chosen on the page: 4, 5, 13 to 19, 21 to 23, 25 to 27, 32 or 33.

**Power.** 500 LEDs would take 25 to 30 A in full white, which a tree does not need. The firmware
estimates the current of every picture and dims it so that the whole tree stays below *Power
supply*, 3 A to begin with. Set this value to what the supply can really deliver, not higher. The
limit is a convenience and no protection: use a closed 5 V supply of the right size and a fuse
in each feed. Do not connect the string to the 5 V pin of a board that is powered by a USB cable.

## Build and install

Needed: Python 3.10 or later, and git. Nothing else has to be installed; the script fetches
PlatformIO and the compiler in the versions noted here, into the project folder.

```
python build.py --test              run the tests and build
python build.py --upload            and install over USB
python build.py --ota ADDRESS       and install over Wi-Fi on a controller running Luminance
python build.py --over-wled ADDRESS and install over Wi-Fi on a controller running WLED
python build.py --monitor           and show what the controller reports over USB
```

The results are in `firmware/`: `Luminance_x.y.z.bin` for updates over Wi-Fi (also on the page,
under *System*), and `Luminance_x.y.z_full.bin` for the first installation of an empty board
over USB at address 0, for example with esptool or its web version. The version x.y.z is written in
[`version.txt`](../../version.txt) in the root folder of the repository, for the firmware and the
application.

A new firmware that crashes three times in a row at its start is replaced by the previous one.

## First start

1. Connect the board and the string and switch on the supply. The string shows red and white
   stripes in a gentle turn.
2. On the phone, join the Wi-Fi network **Luminance-XXXX**. The page opens by itself; if it does
   not, open `http://4.3.2.1`.
3. Choose the home network and enter its password. The controller tries it while its own network
   stays open, and the page tells the result and the new address.
4. Under *LED string and power*, set the *Number of LEDs* and the *Power supply*. *Show first and
   last LED* lights the first LED red, the second green, the third blue and the last one of the
   string white. If the colours are different, change the *Order of colours*; if the last LED stays
   dark, the number of LEDs is wrong.
5. Scan the tree with the application. Until then *Windings round the tree* tells the firmware
   how the string is laid.

The ESP32 only sees 2.4 GHz networks. If several routers or repeaters share one name, it joins the
one with the strongest signal. A tree without any home network works as well: choose *Use without
home Wi-Fi*, and the controller keeps its own, protected network.

### When the controller opens its own network

| Situation | Own network |
|---|---|
| No home network stored | open, without a password |
| Home network gone for four minutes | protected, closes 20 seconds after the home network is back, or after two minutes if a phone is still in it |
| *Use without home Wi-Fi* | protected, always on |
| **BOOT** held for 3 seconds | open for ten minutes |

The password of the protected network is a random one that each controller invents at its first
start. The page and the application show it. Note that during the first set-up the network is open:
somebody nearby who listens at that very moment could read the password of the home network.

**BOOT** held for 12 seconds and then let go erases everything: Wi-Fi, settings, map, pictures.

## Effects

| Group | Effects |
|---|---|
| Colours | One colour, Gradient, Flag |
| Turning | Candy cane, Rainbow spiral, Double helix, Lighthouse |
| Moving | Colour waves, Colour wipe, Rising rings, Ripples, Sweeping plane |
| Nature | Snowfall, Meteor shower, Fire, Aurora, Lava |
| Sparkle | Twinkle, Glitter, Fireworks |
| Pictures | Picture, Text, Own pictures |

The effects are calculated from the position of each LED, not from its number. That is why they
look the same on a string of 100 and of 600 LEDs. The three effects with pictures need a scanned
map; the text knows Latin and Cyrillic letters.

*Own pictures* shows what you have drawn in the application or taken from a photo. The page can also
add a photo: it looks for the subject, leaves out an even background and turns the rest into 16
points. The simpler the subject, the better: between the LEDs a detail of less than three points is
lost. A place without a picture shows a snowman as an example. A picture or film takes up to 32 KB;
all of them together have the 0.9 MB of flash memory that the map shares with them.

Under *By itself* the favourites can follow one another, and the tree can be switched on and off by
the clock. The time comes from the internet, or from the phone if there is none.

## How it is organised

```
include/config.h      what describes the board: pins, names, default time zone
lib/tree/             all decisions and all effects, without any hardware
src/main.cpp          the lights: 50 pictures per second on one processor core
src/network.cpp       Wi-Fi, on the other core; src/radio.cpp talks to the driver
src/web.cpp           the requests of the page and the application
src/wled_app.cpp      the part of the WLED interface that its application needs
src/led_output.cpp    sends the pictures to the string over SPI with DMA
src/storage.cpp       settings, the map and the pictures of the user in the flash memory
src/web_page.h        the page
test/                 the tests of lib/tree, which run on the PC
```

The effects exist a second time in C#, for the preview in the application. Both sides are compared
with the same file, `shared/effects.txt`. After a deliberate change of an effect, write it anew and
change `client/src/Luminance.Core/Effects` accordingly:

```
LUMINANCE_WRITE_GOLDEN=1 python build.py --test
```

Limits: one string of at most 600 LEDs, a classic ESP32 with 4 MB of flash. The S2, S3 and C3 need
small changes that have not been made.

## Security

The page and the interface have no login, as in WLED: everybody in the home network can control the
tree. Pages on the internet cannot, because every change requires a header that a foreign page
cannot send, and the controller only answers to its own name and address. The password of the home
network is stored in the flash memory of the ESP32, is never sent back and never printed. The
controller is not meant to be reachable from the internet.
