# Interface between the controller and the application

This document describes everything that passes between the ESP32 (`controller/Firmware`) and the
phone (`client`). Both sides, and the PC program for experiments, are written against it. The
version of the interface is 1; the controller reports it as `api` in its status.

The interface has five parts: plain HTTP requests for settings and effects, binary messages on a
WebSocket for the scan, a file with the positions of the LEDs, a file for the user’s own pictures,
and the colour code that links a photograph to the numbers of the LEDs.

## 1. Finding the controller

Every controller has an identity of twelve hexadecimal digits, the hardware address of its radio.
The last four of them form its two names:

| Name | Example | Use |
|---|---|---|
| Own network | `Luminance-A1B2` | Wi-Fi network of the controller for the first set-up |
| Host name | `luminance-a1b2.local` | Address in the home network |

In the home network the controller announces the services `_luminance._tcp` (with the identity in
the text field `id`), `_http._tcp` and `_wled._tcp`. The last one makes it visible in the WLED
application as well. In its own network the controller always has the address `4.3.2.1`.

## 2. Requests

All requests go to port 80. Bodies are form fields (`key=value&…`), answers are JSON. A request
that changes something answers with `{"ok":true}` unless stated otherwise. Errors have a status
of 400 or above and one sentence of English text.

Two rules protect the controller against pages on the internet that are open in a browser of the
same household:

- Every request that changes something must carry the header `X-Requested-With: luminance`. A
  foreign page cannot add this header.
- The host in the request must be the address of the controller in numbers or its own host name.

| Request | Purpose |
|---|---|
| `GET /api/status` | What the tree is doing now |
| `GET /api/settings`, `POST /api/settings` | All settings with their ranges; a change answers with the new state |
| `GET /api/effects` | All effects with their parameters and values, and all palettes |
| `POST /api/effect` | Show an effect: `effect` (key), any of its parameters, `text`, `reset=1` for the original values |
| `POST /api/show` | A picture for checking: `what` = `band`, `led` (with `led`), `identify`, `order`, `none`; `seconds` |
| `POST /api/scan` | `on=1` starts scan mode, `on=0` ends it (section 3) |
| `GET /api/layout`, `POST /api/layout` | The positions of the LEDs (section 4); sent as a file upload |
| `GET /api/films` | The places for own pictures and what is stored there (section 5) |
| `GET /api/film`, `POST /api/film`, `DELETE /api/film` | The picture in the place `slot`; sent as a file upload |
| `POST /api/drawing` | Show a picture for `seconds` without storing it, as a file upload |
| `GET /api/live` | The colours the LEDs show, three bytes (red, green, blue) for each |
| `GET /api/networks` | Wi-Fi networks in reach; `search=1` starts a new search |
| `GET /api/wifi`, `POST /api/wifi` | State of the connection; try a home network with `name` and `password` |
| `POST /api/time` | `utc` in seconds since 1970, for houses without internet |
| `POST /api/reset` | `what` = `wifi`, `layout`, `effects` or `all` |
| `POST /api/restart` | Restart |
| `POST /update` | New firmware, as a file upload |

The parameters `slot` and `seconds` of these requests stand in the address, because the body holds
the file.

The number `rev` in the status rises with every change of a setting, an effect or an own picture. A
client that sees a value it did not cause itself reads all of them again.

### Settings

The settings are whole numbers. Their keys, ranges and defaults are defined in one table,
`controller/Firmware/lib/tree/src/tree/settings.h`. Two texts are changed in the same way: `name`
and `timeZone`, the latter as a POSIX rule such as `EET-2EEST,M3.5.0/3,M10.5.0/4`.

### Joining the home network

1. The phone joins the network of the controller, which is open while no home network is stored.
2. `GET /api/networks` lists the networks in reach.
3. `POST /api/wifi` with `name` and `password` starts an attempt. The network of the controller
   stays in place during the attempt.
4. The phone reads `GET /api/wifi` every second. `attempt` changes from `connecting` to one of
   `connected`, `wrong_password`, `not_found`, `no_address` and `failed`. Only details that worked
   are stored.
5. After success `ip` holds the new address. The network of the controller closes when the phone has
   left it, or after two minutes.

The radio of the ESP32 works on one channel at a time. When it joins the router it therefore takes
its own network to the channel of the router, and a phone may lose the connection for a moment. The
result remains readable until the next attempt, so the phone simply asks again.

The password of the home network is never sent back. `GET /api/wifi` does contain the name and
password of the controller’s own network (`ownName`, `ownPassword`). The controller invents this
password at its first start. It is needed when the own network opens because the home network has
been missing for four minutes, or when the tree is used without any home network.

## 3. Scan mode

During a scan the LEDs show coded pictures in quick succession, and the phone must know exactly
when each of them is visible. The pictures are therefore loaded in advance, and the controller
confirms each one only after the LEDs have received it completely.

`POST /api/scan` with `on=1` darkens the tree and answers with

```json
{"leds":500,"pictures":20,"level":112,"silence":60}
```

`level` is the highest value at which all LEDs together can show one colour without exceeding the
power supply. Everything else happens in binary messages on the WebSocket `/ws`. Numbers of more
than one byte start with the lowest byte.

| Direction | Bytes | Meaning |
|---|---|---|
| to the controller | `01 picture data…` | Load a picture. LED *i* has two bits, at position (*i* mod 4) · 2 of byte ⌊*i* / 4⌋ |
| to the controller | `02 picture seq seq` | Show it. `seq` is chosen by the phone, from 1 |
| to the controller | `03 r g b` four times | The four colours the two bits stand for; the first is normally darkness |
| to the controller | `04` | End of the scan |
| to the phone | `82 status seq seq t t t t` | Status 0: the LEDs show the picture since time *t* (microseconds of the controller’s clock). Status 1: this picture was never loaded |

The controller limits the colours to `level`. It leaves scan mode by itself after 60 seconds without
a message, so that a phone that has gone cannot leave the tree in the dark.

## 4. The map

The positions of the LEDs travel and are stored as one file of 32 + 8 · *n* bytes, that is 4,832
bytes for 600 LEDs. All numbers are little-endian. Lengths are given in 1/16384 of the height of the
tree from its lowest to its highest LED.

| Offset | Type | Content |
|---|---|---|
| 0 | 4 characters | `LMAP` |
| 4 | u8 | Version, 1 |
| 5 | u8 | Size of a record, 8 |
| 6 | u16 | Number of LEDs, *n* |
| 8 | u8 | 1 guessed, 2 seen from the front only, 3 from several sides |
| 9 | u8 | 0 |
| 10 | u16 | Height of the tree in millimetres, 0 if unknown |
| 12 | u16 | Radius of the cone at the bottom |
| 14 | u16 | Radius of the cone at the top |
| 16 | u16 | Typical distance between neighbouring LEDs |
| 18 | u16 | 0 |
| 20 | u32 | Identity of this map, a random number |
| 24 | u32 | 0 |
| 28 | u32 | CRC-32 (as in zip files) of bytes 0 to 27 and all records |

Each record describes one LED, in the order of the string:

| Offset | Type | Content |
|---|---|---|
| 0 | i16 | *x*, to the right, seen from the front |
| 2 | i16 | *y*, upwards: 0 at the lowest LED, 16384 at the highest |
| 4 | i16 | *z*, towards the viewer in front of the tree |
| 6 | u8 | Reliability from 0 to 100 |
| 7 | u8 | Flags: 1 placed between its neighbours, 2 depth estimated, 4 position unknown, 8 switched off, 16 moved by hand |

The trunk stands at *x* = *z* = 0. The controller checks length, version, checksum and shape before
it stores a map, and it replaces the previous one only after the new file has been read back without
an error.

## 5. Own pictures

The effect `film` shows a picture of the user’s own, still or moving. The controller has 16 places for
them and shows an example, `shared/sample.film`, for a place that is empty. The parameter `film` of
the effect is the number of the place.

`GET /api/films` lists what is stored:

```json
{"rev":12,"slots":16,"longest":32768,"films":[{"slot":0,"id":3965157121,"bytes":1771,"width":16,"height":18,"frames":6}]}
```

`id` is the checksum of the file; a client that has seen the same number before need not read the
picture again. A picture is a small raster that knows nothing of the LEDs, so it fits every tree and
stays right after a new scan. Its file is at most 32,768 bytes long, all numbers are little-endian:

| Offset | Type | Content |
|---|---|---|
| 0 | 4 characters | `LFLM` |
| 4 | u8 | Version, 1 |
| 5 | u8 | Width in points, *w*, from 1 to 32 |
| 6 | u8 | Height in points, *h*, from 1 to 32 |
| 7 | u8 | Number of colours, *c* |
| 8 | u16 | Number of frames, *n*, from 1 to 1000 |
| 10 | u16 | 0 |
| 12 | u32 | CRC-32 of bytes 0 to 11 and all bytes from 16 |
| 16 | *c* · 3 bytes | The colours: red, green and blue as the LEDs receive them |
| | *n* · u16 | Duration of each frame in milliseconds, at least 10 |
| | *n* · *w* · *h* bytes | The points of each frame, row by row from the top left: 0 is the ground of the effect, 1 the first colour |

An LED gives half the light for half the value, which is not so for the pixels of a photograph. A
client that makes a film from a photograph therefore converts its colours to amounts of light.

The duration of a film is adapted slightly, so that it runs a whole number of times in one turn of the
clock of the effects (4,096 seconds) and never jumps.

`POST /api/drawing` serves an editor: the picture is only kept in memory and appears on the tree for
`seconds` (60 if missing, at most 600) or until `POST /api/show` with `what=none`. Meanwhile
`showing` in the status is `drawing`.

## 6. The colour code

One view of the scan consists of 16 pictures:

| Pictures | Content | Purpose |
|---|---|---|
| 0 | All LEDs dark | Light of the room |
| 1 to 3 | All red, all green, all blue | How this camera sees the three colours |
| 4 to 15 | Code pictures | The number of each LED, one colour per picture |

The numbers are written in the extended ternary Golay code. It consists of 729 words of twelve
symbols, any two of which differ in at least six places. A word may therefore be read with one
wrong and one missing symbol, or with three missing ones, and is still recognised without doubt
(twice the errors plus the missing symbols must not exceed three). LED *i* receives word *i* of a
fixed order in which every colour appears at least twice in each of the first 606 words. Every code
picture uses the three colours in an order of its own, so that a string with an exchanged colour order
does not produce valid words for wrong numbers.

The generation of the table is defined by `client/src/Luminance.Core/Code/GolayCode.cs`; its
checksums are part of the tests.

## 7. Equality of controller and preview

The application calculates the same effects as the controller in order to show a preview. The file
`shared/effects.txt` holds the colours of all effects for a fixed tree (`shared/effects.lmap`) at
several times and settings. The firmware writes it, and the tests of both sides compare their
results with it.
