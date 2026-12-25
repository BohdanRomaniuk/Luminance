# Decisions

This document records the decisions on which Luminance rests: the question, the choice, the alternatives
that were rejected, the reason, and what would be a reason to reconsider. The
[plan](../plan.md#4-decisions) lists some of them in one line each; here the reasoning is given. What
the parts are and how the methods work is described in [`architecture.md`](architecture.md) and
[`algorithms.md`](algorithms.md).

The reasons come from the plan, the code and the history of the repository. A reason that is recorded in
none of them is marked as an *assumption*. Where no alternative is named, none is recorded.

Two circumstances explain many of the choices. After the set-up the tree has to work without the phone
and without the internet. And no board, no LEDs and no real camera were available while the programs
were written, so everything had to be testable on a computer.

## Controller

### 1. Which board?

- **Choice:** a classic ESP32 with 4 MB of flash memory.
- **Rejected:** the S2, S3 and C3. They need small changes that have not been made. The S2 and the C3
  also have only one processor core, whereas the firmware keeps lights and network on separate ones.
- **Reason:** the plan presupposes this board. The partition table (`partitions.csv`) is that of WLED
  for it, so that a change between both programs is possible over Wi-Fi.
- **Reconsider** if the firmware outgrows its slot of 1.5 MB, or if the board is no longer sold.

### 2. What is the firmware built with?

- **Choice:** PlatformIO with the community's platform for the ESP32, which contains Arduino core
  3.3.13. Every version is pinned in `platformio.ini`, and the firmware uses no further library.
- **Rejected:** the platform of PlatformIO itself, which stopped at version 2 of the core; versions that
  are not pinned.
- **Reason:** a build next year has to give the same firmware as today. In addition, `Server` in
  `web.cpp` uses inner members of the library that may change with every version.
- **Reconsider** if a correction is needed that only a later core contains. Then `Server` and the two
  properties of the Wi-Fi library ([architecture, 2.7](architecture.md#27-wi-fi)) have to be checked
  again.

### 3. How are the LEDs driven?

- **Choice:** the SPI unit sends the finished bits from memory by itself (`led_output.cpp`).
- **Rejected:** the library `led_strip`, which was planned at first. It follows the same principle, but
  would be the only foreign library in the firmware.
- **Reason:** no program has to keep up with the signal. Neither Wi-Fi nor writing to the flash memory
  can disturb a picture on its way, and such disturbances are what makes a string flicker.
- **Reconsider** if a real string does not accept the signal, or if a second data line is needed.

### 4. How many LEDs?

- **Choice:** at most 600 on one data line.
- **Rejected:** the 729 numbers that the colour code provides.
- **Reason:** 600 LEDs need 16.5 ms for a picture, so that 50 pictures a second are just possible.
  Moreover only 606 words of the code contain every colour at least twice, and the reading of the
  photographs relies on that.
- **Reconsider** for longer strings together with a second data line. The limit is found in `kMaxLeds`
  (`led_map.h`), in the range of `leds` (`settings.h`) and in `LedMap.MaxLeds`.

### 5. Who calculates the effects?

- **Choice:** the controller. The phone calculates the map, and the effects a second time for its
  preview.
- **Rejected:** effects that the phone calculates and sends, because the tree has to work without it.
- **Reason:** a slider has to act at once, and an effect has to run without the phone. The map, on the
  other hand, needs the memory and the computing power of the phone.
- **Price:** every effect exists twice, in C++ and in C#. `shared/effects.txt` uncovers every deviation.
- **Reconsider** if this double work becomes a burden. `lib/tree` contains no hardware and could be
  compiled for the phone; this has not been tried.

### 6. What happens after a bad update?

- **Choice:** the previous firmware stays in the second slot, and after three crashes in a row the
  controller returns to it (`boot_guard`).
- **Reason:** a bad update over Wi-Fi must not leave the tree dark until somebody arrives with a USB
  cable.
- **Reconsider** if updates fail in another way. The guard only counts crashes; a firmware that runs but
  no longer reaches the network is not recognised.

### 7. How is the power supply protected?

- **Choice:** the firmware estimates the current of every picture and dims it if it exceeds the limit
  (`PowerLimiter`). The limit is a setting, 3 A at first, and cannot be switched off.
- **Reason:** 500 LEDs would take 25 to 30 A in full white, which a tree does not need. The estimate is
  a convenience and no protection; a supply of the right size and a fuse in each feed remain necessary.
- **Reconsider** the values in `PowerModel` if a measurement on the real string deviates from them.

## Scan

### 8. How does an LED show its number?

- **Choice:** by a series of twelve colours from an error-correcting code (`GolayCode`).
- **Rejected:** lighting one LED after another. At five pictures a second, 500 LEDs would take 100
  seconds for each side of the tree instead of 3.2. Also rejected: a binary code of light and darkness.
  It would need ten pictures instead of twelve, but a single misread picture would turn an LED into
  another.
- **Reason:** an error has to be noticed, because an LED at a wrong place disturbs more than one whose
  place is known to be uncertain. Any two series differ in at least six places, so a single error is
  repaired and a larger one normally recognised. Moreover, every LED shines in every code picture, so
  that photographs from a moving hand can be aligned.
- **Reconsider** if real cameras do not tell the three colours apart reliably. Only the application
  knows the code. The controller stores up to 20 pictures with two bits for each LED, so another code of
  this size needs no new firmware.

### 9. How fast may the pictures change?

- **Choice:** at most five times a second (`Scanner.LeastPerPicture`), with a warning before the scan.
- **Reason:** faster changes of large areas can be dangerous for people with photosensitive epilepsy.
- **Reconsider** only downwards. The firmware has no limit of its own, so every client has to keep to
  this one. The application itself may exceed it for a moment at the beginning of a view, when it
  [compares the clocks](algorithms.md#2-matching-photographs-with-pictures).

### 10. Which photograph belongs to which picture?

- **Choice:** the controller and the camera both state times, and `Scanner` compares them.
- **Rejected:** waiting for a fixed time. In a test on the computer this failed in two of five cases.
- **Reason:** a busy phone or a slow Wi-Fi delays frames by an unknown time.
- **Reconsider** if the time stamps of real phones prove unreliable, which only a real scan can show.

### 11. How do several views become one map?

- **Choice:** the positions of the camera and of all LEDs are calculated together from all views
  (`TreeSolver`).
- **Rejected:** a simpler method, which was unreliable with four views at right angles.
- **Reason:** four views suffice, and nobody has to go round the tree in eight steps.
- **Reconsider** the expected deviations in `MapBuilder` and `TreeSolver`, not the method, if real trees
  show larger errors than the simulation. They have only been tried with simulated photographs.

## Interface and network

### 12. How do phone and controller talk?

- **Choice:** requests with plain form fields and answers in JSON; binary messages on a WebSocket only
  for the scan. `wled_app.cpp` adds the small part of the WLED interface with which the application of
  WLED shows, switches and dims the tree. It reports updates as switched off, so that this application
  never offers to install WLED.
- **Reason:** all settings are whole numbers in one table, so that one small piece of code each stores,
  checks and sends them. A scan is different: the phone has to know exactly when a picture is visible.
  The pictures are therefore loaded in advance, and each is confirmed with the time at which the LEDs
  showed it. That forms were preferred to JSON in the requests is not explained anywhere; presumably
  because the web server of the library takes them apart by itself (*assumption*).
- **Reconsider** if a client needs nested data. A change that older applications do not understand has
  to raise `kApiVersion`, and the application then has to compare it, which it does not do yet.

### 13. Who may control the tree?

- **Choice:** everybody in the home network, without a login, as in WLED. A change needs the header
  `X-Requested-With: luminance`, and every request has to name the controller itself as its host. The
  password of the home network is never sent back or printed. That of the controller's own network is
  shown, because it is needed later.
- **Rejected:** a login.
- **Reason:** the danger to be averted is a page on the internet that is open in a browser of the
  household. Such a page cannot add the header, and if it points its own name to the address of the
  controller (DNS rebinding), the host in the request betrays it.
- **Reconsider** if the controller is to be reachable from the internet. It is not meant for that:
  whoever reaches it can also install firmware.

### 14. How does a new controller enter the home network?

- **Choice:** it opens a network of its own at the address 4.3.2.1. It needs no password until a home
  network is stored, and for ten minutes after the button was held. It appears again when the home
  network has been missing for four minutes, because after a power cut a router starts more slowly than
  the controller, and it stays on if the user wants no home network. In these two cases it has a
  password that every controller invents for itself.
- **Rejected:** a password in the source code, which is known to everyone; an address from the ranges
  for home networks, with which phones do not offer to open the page by themselves.
- **Reason:** the set-up has to succeed without prior knowledge.
- **Reconsider** if the remaining risk is not acceptable: during the first set-up somebody nearby could
  read the password of the home network. A guest network avoids this.

### 15. Which of several routers is joined?

- **Choice:** at every attempt the one with the strongest signal (`radio.cpp`). While the connection
  lasts, the controller stays with its router.
- **Rejected:** the default of the library, which takes the first router with the right name and could
  thus choose the farthest. A change to a stronger router during operation was not built in, presumably
  because a tree does not move (*assumption*).
- **Reconsider** if the connection stays weak, for example because the nearer router started later after
  a power cut.

## Application

### 16. Which technology, and which phone first?

- **Choice:** .NET MAUI, for Android first.
- **Reason:** not recorded; the first experiments of 2022 already used it, which presumably decided the
  matter (*assumption*). Its advantage is that nearly everything is written once. For an iPhone only
  four parts have to be added: the camera, the Wi-Fi, the surface for pictures and the reading of
  photographs. They need a computer with macOS, which GitHub provides for public repositories, and the
  distribution a paid account.
- **Reconsider** if the camera test (`client/CameraTest`) shows that a phone offers a fixed exposure,
  but the application does not obtain it.

### 17. How is the camera controlled?

- **Choice:** `LockedCamera` passes fixed values for exposure, sensitivity, white balance and focus to
  the camera of Android. The brightness of the LEDs is adapted to them.
- **Rejected:** the camera view of the toolkit alone, which has no settings for these values.
- **Reason:** the colours of an LED can only be compared between photographs that were taken in the same
  way. The exposure of 10 ms is longer than some dimming cycles of an LED, so that every photograph
  shows its true brightness.
- **Reconsider** after the first report of the camera test. On a phone without manual control the values
  that it has chosen itself are held.

### 18. Why own routines for the preview and for GIF files?

- **Choice:** `TreePainter` and `GifReader` in `Luminance.Core`.
- **Rejected:** SkiaSharp, which has no release for .NET 11 yet; the usual decoder of Android, which
  returns only the first frame of an animation.
- **Reason:** both routines need no library, give the same result on every phone and are tested on the
  computer.
- **Reconsider** if the preview is too slow on real phones.

### 19. What is stored of the user's own pictures?

- **Choice:** a small raster, usually with 16 points on the longer side, which the controller lays on
  the tree (`Film`). While somebody draws, the tree shows the picture without storing it.
- **Rejected:** films with a colour for every LED, which take 1.8 KB for each frame with 600 LEDs; a
  finer raster, because between the LEDs a detail of less than three points is lost.
- **Reason:** a frame takes a few hundred bytes, fits every tree and stays right after a new scan. Only
  on the tree can the user judge whether a picture is recognised.
- **Reconsider** for much denser strings. The file permits 32 points for each side, so only
  `FilmMaker.UsualSide` and `SIDE` in `filmPoints()` of the web page would have to change.

### 20. How can all this be tested without a tree?

- **Choice:** the logic of both programs stands apart from the hardware (`lib/tree`; `Luminance.Core`,
  `Luminance.Device`, `Luminance.ViewModels`). A simulated tree, camera and controller pass through the
  same code as the real ones.
- **Rejected:** keeping the behaviour of the pages in the application project, where it could only be
  tried on a phone.
- **Reason:** no hardware was available. A failed scan can also be calculated again from its photographs
  (`Luminance.Lab replay`) and becomes a test for later versions.
- **Reconsider** the simulation (`VirtualCamera`) as soon as photographs of a real tree exist. What it
  cannot show is listed in [section 6 of the plan](../plan.md#6-verification-without-hardware).
