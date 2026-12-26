# Plan of the application and the controller

This document describes how the application for the phone and the firmware of the controller are
built, which decisions were made and for what reason, in which order the work proceeds, and what
has been verified so far. It follows the proposal that preceded it and states where the work deviates
from it. The interface between the two programs has a document of its own, [`protocol.md`](protocol.md).

## 1. Aim

A string of ordinary WS2812B LEDs hangs irregularly on a Christmas tree. The controller knows only
the order of the LEDs on the wire, not where they are. If the position of every LED is known, light
can move over the tree as over a surface: a band rises evenly, a spiral winds round the trunk, a
picture appears on the front. The application determines these positions with the camera of the
phone, and the controller uses them for its effects.

Three requirements follow from the use in a household:

1. The set-up has to succeed without prior knowledge, in the manner of WLED.
2. After the set-up the tree has to work without the phone and without the internet.
3. An error in the recognition has to be noticed. An LED at a wrong position disturbs the picture
   more than one whose position is known to be uncertain.

The work rests on four assumptions: a classic ESP32 with 4 MB of flash memory, a 5 V string of up to
600 LEDs on one data line, Android as the first platform, and no need for Home Assistant.

## 2. Division of the work

```mermaid
flowchart LR
    phone["<b>Phone</b><br/>camera, calculation of the map,<br/>sliders and preview"]
    esp["<b>ESP32</b><br/>stores the map,<br/>calculates the effects"]
    string["<b>LED string</b><br/>WS2812B, 5 V"]
    phone -- "pictures of the scan, map, settings" --> esp
    esp -- "time at which a picture was shown, state" --> phone
    esp -- "one data line, 50 pictures a second" --> string
    string -. "light" .-> phone
```

The phone calculates the map, because this needs memory and computing power. The controller
calculates the effects, because the tree has to work without the phone and a slider has to act at
once. The phone calculates the same effects a second time for its preview. A common file of expected
values, `shared/effects.txt`, ensures that both calculations agree.

| Part | Folder | Technology |
|---|---|---|
| Firmware | `controller/Firmware` | Arduino core 3.3.13 for the ESP32, built with PlatformIO |
| – its logic, tested on the computer | `controller/Firmware/lib/tree` | C++ without any hardware |
| Application | `client/src/Luminance.App` | .NET MAUI 11 |
| – what its pages show and do | `client/src/Luminance.ViewModels` | C#, tested without a phone |
| – connection, scan, simulated controller | `client/src/Luminance.Device` | C# |
| – colour code, image analysis, geometry, effects | `client/src/Luminance.Core` | C# |
| Program for experiments on the computer | `client/tools/Luminance.Lab` | C# |

## 3. The scan

1. The controller receives the 16 pictures of a view in advance: dark, all LEDs red, all green, all
   blue, and twelve pictures of a colour code.
2. In the twelve code pictures every LED passes through its own series of colours. The series are words
   of the extended ternary Golay code, and any two of them differ in at least six places. A colour that
   was read wrongly is therefore repaired or recognised as an error; it does not turn one LED into
   another.
3. The phone requests one picture after another. The controller answers when the LEDs show it, and
   states the time by its own clock. The camera states when each frame was taken. A frame is used only
   if it was taken while the picture was visible.
4. The phone searches the frames for light spots, reads the colour of each spot in every picture, and
   assigns the LED.
5. From two or more views the positions of the camera and of the LEDs are calculated together, so that
   all lines of sight fit as well as possible. The conical shape of the tree, the order on the string
   and the direction of gravity support the calculation where few LEDs are visible from two sides.
6. LEDs that were never seen are placed between their neighbours on the string and marked. They can be
   corrected by hand on the map.

At most five pictures are shown in a second, because faster changes can be dangerous for people with
photosensitive epilepsy. The application warns of the flashing before it begins.

Four sides are the usual number, and the application then offers to finish. Whoever has the patience can
take further views from between the others. The following table shows what they gain. It is the average
of six simulated trees of 180 cm with 500 LEDs each, calculated from simulated photographs.

| Views | LEDs seen from two sides or more | Typical error | Error of 90 % of the LEDs |
|---|---|---|---|
| 4 | 83 % | 1.3 cm | below 3.2 cm |
| 5 | 94 % | 1.4 cm | below 2.4 cm |
| 6 | 97 % | 1.4 cm | below 2.1 cm |
| 8 | 99 % | 0.9 cm | below 1.2 cm |

A detail of a picture has to be about 15 cm wide before it is recognised among the LEDs of such a tree.
Compared with this, an error of 3 cm is small, so that four sides suffice for all effects.

## 4. Decisions

| Decision | Reason | Compared with the proposal |
|---|---|---|
| All views are calculated together (bundle adjustment) | The simple method was unreliable with four views at right angles. With this one they are sufficient, and nobody has to go round the tree in eight steps | Planned for step 7, in use since step 3 |
| Frames and pictures are matched by time stamps | A busy phone or a slow Wi-Fi delays frames by an unknown time. In a test on the computer, waiting for a fixed time failed in two of five cases | New |
| The LEDs are driven through the SPI unit of the ESP32 with direct memory access | A picture is stored completely before it is sent, so that neither Wi-Fi nor flash memory can interrupt it | Same principle, own code instead of the library `led_strip` |
| The preview is drawn by a routine of the project | SkiaSharp has no release for .NET 11 yet. The own routine needs no further library and also runs on the computer, where it is tested | Instead of SkiaSharp |
| What the pages do is a project of its own | It can be tested without a phone | New |
| The own network of the controller is open only during the first set-up. Later it has a password that differs from device to device | A password in the source code is known to everyone | As proposed |
| If several routers share the name of the home network, the controller joins the one with the strongest signal | The library takes the first one it finds, in the order of the channels, and this may be the farthest. The search of all channels takes a little longer | New |
| A picture of the user's own is a small raster of 16 points on its longer side, and the controller places it on the tree | Between the LEDs a detail of less than three points is lost, so a finer raster would gain nothing. A picture takes a few hundred bytes and stays right after a new scan | The proposal planned films with a colour for every LED, which take 1.8 KB for each picture with 600 LEDs |
| While somebody draws, the controller shows the unfinished picture, but does not store it | The tree is the only place where the user can judge whether the picture is recognised | New |
| The phone reads animated GIFs with a routine of the project | The usual decoder of Android returns only the first picture of an animation. The own routine returns all of them, is the same on every phone and is tested on the computer | New |
| The application contains a simulated tree | The whole procedure can be tried and tested without hardware | New |

One risk remains deliberately. During the first set-up the password of the home network is transmitted
over the open network of the controller. WLED protects its network with a password, but this password is
published and the same for all devices, so the difference is small. Whoever does not accept the risk can
connect the tree to a guest network.

## 5. Order of the work

The criteria are those of the proposal.

| Step | Finished when | State |
|---|---|---|
| 1. Camera test | Manual exposure is available, 1080p pictures arrive at 15 per second or more for a minute, and the values read back do not change | Written. The report from the phone is still to come |
| 2. Controller | 500 LEDs run for an hour without flicker while pages are loaded, an update is installed and a map is written | Written. Tested in the emulator, without a real radio and without LEDs |
| 3. Mapping library | All tests pass, and on a board with 50 LEDs at known places no LED gets a wrong number | The tests pass. The trial with real LEDs is open |
| 4. First complete path | A band of light rises evenly on the real tree | Reached in the simulation |
| 5. Three to four views, map round the cone, 22 effects | Stripes wind round the tree without a seam at the back | Written. Checked in the preview |
| 6. Complete application: set-up, effects with sliders, preview, correction of single LEDs, English and Ukrainian | Another person sets up the string without help | Written. Tried on a virtual phone |
| 7. Refinement: eight views, films | Pictures and text are legible from any side of the tree | Written. Pictures and text can be repeated round the tree, the user draws pictures and films or takes them from a photograph, and up to eight views are possible. How well a picture is recognised has to be judged on the real tree |
| 8. iPhone | The same scan works on an iPhone | Open. Camera, Wi-Fi, the surface for the preview and the reading of photos need a version for iOS |

## 6. Verification without hardware

No board, no LEDs and no real camera were available for this work. The following substitutes were
used instead.

| Subject | Method | Result |
|---|---|---|
| Logic of the firmware | Tests on the computer | All 77 tests pass |
| Firmware except for Wi-Fi and LED signal | Run in the ESP32 emulator of Espressif, which has neither; requests, scan, own pictures, updates, a power cut and the web page | All 114 checks of the requests and all 68 checks of the page pass |
| Joining the home network | The firmware ran in the emulator with its real Wi-Fi code. Only the driver of the radio was replaced, by a routine that imitates six routers, three of them with the name of the home network | The controller joins the strongest of the three, changes to the next one when it disappears, and returns by itself after a restart and after a loss of the network. It recognises a wrong password and an unknown name. After four minutes without the home network it opens its own, protected network, and closes it when the home network is back |
| Colour code, geometry, effects, own pictures, preview | Tests with simulated trees and photographs | All 142 tests pass |
| Connection and scan | Tests with a slow phone, a trembling hand, a slow network, a lost connection and a silent camera | All 68 tests pass |
| Pages of the application | Tests of their behaviour | All 51 tests pass |
| Application on a phone | A virtual phone with Android 11. The simulated tree was scanned from two sides, single LEDs were corrected, and effects, colours, texts and settings were changed. Pictures were drawn with the finger and made from a photograph and an animated GIF. The pages were viewed in English and Ukrainian | Works |
| Application and firmware | The virtual phone was connected with the emulated controller | Changes arrive in both directions, and a corrected LED is stored. A drawing is shown while it is made, and the picture stored afterwards agrees with it point by point |
| Firmware and scan | The program for experiments scans the emulated controller from four sides. The photographs are simulated from the colours the controller really shows | 494 of 500 LEDs are recognised. On a tree of 180 cm they are typically 1.0 cm and in 90 % of the cases less than 2.9 cm from their true place, and the band of light rises evenly |
| Camera, application and firmware | The camera of the virtual phone shows a test picture without LEDs | The photographs arrive upright, with the right colours and in step with the controller. The application reports that it cannot read any colours |
| Update of the firmware | An emulated controller with version 0.1.0, a map and settings of its own received version 0.2.0 over the network | The map, all settings, the text and the values of every effect are unchanged |
| Photographs of a scan that failed | A recorded scan was shared from the virtual phone and calculated again on the computer | The computer finds the same LEDs and reports the failed view as unreadable |

In all other runs the two files that speak to the Wi-Fi and to the LEDs, `radio.cpp` and
`led_output.cpp`, were replaced by simple stand-ins. The LED output and the driver of the radio have
therefore never run. The finished firmware file starts in the emulator as well, but it stops where it
switches on the radio. The part of the application that joins the network of a new controller, and
finds it in the home network, has not been tried either. In addition, the substitutes cannot show

- whether the LEDs accept the signal of the board electrically, and how the string behaves at its full
  length;
- how a real camera reproduces the colours of the LEDs, how strongly bright LEDs outshine their
  neighbours, and whether the phone keeps its settings constant;
- how reflections in ornaments and windows affect the recognition, which the simulation contains only
  in a simple form;
- how the set-up behaves with a particular phone and a particular router.

## 7. First start with hardware

The order limits the possible causes of an error to one part at a time.

1. **Camera.** Run the camera test on the phone and send its report. If exposure or white balance
   cannot be fixed, the scan has to be adapted before anything else.
2. **Board without LEDs.** Install the firmware over USB, carry out the set-up and open the web page.
3. **About ten LEDs on the desk**, at the 5 V supply that the tree will use. *Test it on the tree* has to
   show red, green and blue at the beginning and white at the end.
4. **50 LEDs at known places**, for instance fixed to a box at measured distances. Scan them from three
   sides and compare the map with the measurement.
5. **The tree.** Set the number of LEDs and the power supply, scan from three or four sides, and let the
   band of light rise. It has to climb evenly and then go once round the tree.

If a scan fails, *Settings → Share the photos of the last scan* sends the photographs, also those of the
last view that was refused (about 20 MB for each view). They can be calculated again on the computer. In
this way an error found on one tree becomes a test for all later versions.

## 8. Open points

- **Camera settings.** The scan uses an exposure of 10 ms at the lowest sensitivity and adapts the
  brightness of the LEDs to it. The report of the camera test shows whether the phone permits this.
- **More than 600 LEDs.** The code provides 729 numbers. The map and the LED output are limited to 600,
  because one data line then still allows 50 pictures a second.
- **Trees in a corner.** From two adjacent sides mainly the front of the tree is measured; the remaining
  LEDs are placed between their neighbours. How much this disturbs the effects has to be judged on the
  real tree.
- **iPhone.** Building for it requires a computer with macOS, which GitHub provides free of charge for
  public repositories. Distribution requires a paid developer account of Apple.
- **Patents.** The manufacturer of Twinkly holds patents on locating lights with a camera. Private use is
  exempt in many European countries; a product for sale needs professional advice first.
