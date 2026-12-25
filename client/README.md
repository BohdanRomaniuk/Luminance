# Luminance application

The application for the phone. It finds a Luminance controller, brings it into the home Wi-Fi,
photographs the Christmas tree to learn where every LED hangs, and controls the effects.

It is written in C# with .NET MAUI, for Android first. The iPhone needs its own version of four small
parts: the camera, the Wi-Fi, the surface for the preview and the reading of photos. Everything else
is shared.

## Projects

| Folder | Content |
|---|---|
| `src/Luminance.Core` | Colour code, search for light spots, geometry, effects, own pictures, drawing of the preview. Knows neither phone nor network |
| `src/Luminance.Device` | Connection to the controller, the procedure of a scan, and a simulated controller with a simulated tree and camera |
| `src/Luminance.ViewModels` | What the pages show and do, and all texts in English and Ukrainian. Runs and is tested without a phone |
| `src/Luminance.App` | Pages, controls, and the parts that Android does in its own way (`Platforms/Android`) |
| `tests/` | Tests for the first three |
| `tools/Luminance.Lab` | Program for the computer: scans a simulated or a real controller, and calculates recorded scans again |

`Luminance.slnx` holds all of them. [`CameraTest`](CameraTest/README.md) is an application of its own:
it checks whether a phone can hold its camera settings, on which the scan depends. The first
experiments of 2022 are in [`experiments/`](../experiments/README.md).

## Build

Needed: the .NET 11 SDK, its Android workload, and the Android SDK with platform 37.

```
dotnet workload install maui-android
```

Tests, which need no Android at all:

```
dotnet test tests/Luminance.Core.Tests
dotnet test tests/Luminance.Device.Tests
dotnet test tests/Luminance.ViewModels.Tests
```

The application as an APK file for the phone:

```
dotnet publish src/Luminance.App -c Release -f net11.0-android
```

The file is then in `src/Luminance.App/bin/Release/net11.0-android/publish`, with a name that ends in
`-Signed.apk`. Android 7 or later is required, and Android 10 or later for joining the network of a
new controller from inside the application.

An older version of the Luminance application has the same identity. If it is still on the phone, it
has to be uninstalled first.

## Try it without hardware

*Try it without a tree* on the first page opens a simulated tree with 300 LEDs. It has everything a
real one has: the scan with photographs from a simulated camera, the map, all effects and settings.

On the computer, `Luminance.Lab` does the same and compares the result with the true positions:

```
dotnet run -c Release --project tools/Luminance.Lab -- demo 300 4
```

## Own pictures

The effect *Own pictures* shows what the user has drawn or taken from a photo. A picture has 16 points
on its longer side; several of them, one after another, make a film. While somebody draws, the
controller shows the unfinished picture in place of the effect, so the tree follows the finger. Only
*Save* stores it.

A photo or an animated GIF is prepared in `Luminance.Core/Films`: `FilmMaker` recognises an even
background and leaves it out, cuts the picture to its subject, and brightens it, because dark colours
hardly show on LEDs. `GifReader` reads the pictures of a GIF without the help of the phone, so that
its result can be tested on the computer. The file that the controller stores is described in
[`docs/protocol.md`](../docs/protocol.md).

## When a scan goes wrong

The application keeps the photographs of the last scan, and also those of the last view that it could
not use. *Settings → Share the photos of the last scan* sends them as one file, which can be calculated
again on a computer:

```
dotnet run -c Release --project tools/Luminance.Lab -- replay FILE
```

## Texts

Texts are written in English where they are used, `Text.Of("…")` in the code and `{app:T '…'}` in the
pages. `Ukrainian.cs` translates them. A test fails if a translation is missing or no longer needed.
