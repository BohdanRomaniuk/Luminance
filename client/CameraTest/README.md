# Camera test

A small Android app that answers one question before the Luminance app is written: can a .NET MAUI app keep the camera of a given phone at fixed settings? Mapping the LEDs depends on it. The colours of an LED can only be compared between pictures when the exposure, the sensitivity, the white balance and the focus stay the same.

## Running the test

1. Open the app and allow the camera.
2. Point the rear camera at a lit part of the room where nothing moves, such as a wall next to a lamp.
3. Keep the phone still, press **Start** and wait a little over a minute with the app on the screen.
4. Press **Copy report** and send the text back.

The app has no internet permission. The report holds the phone model, the Android version and the measured values, and it leaves the phone only when you send it. No pictures are stored.

## What it checks

The camera is set to 1/100 s, its lowest ISO, daylight white balance and a focus of 2.5 m. The app then compares what the camera reports for every picture with these values.

| Check | Passes when |
|---|---|
| Exposure time, sensitivity | within 5 % of the requested value and unchanged for a minute |
| White balance | not automatic, and the colour gains stay within 2 % |
| Focus | not automatic, and the lens stands still |
| Lens | the phone does not switch to another lens |
| Picture size | 1920 × 1080 |
| Picture rate | at least 15 per second in every ten seconds |
| Effect on the picture | a quarter of the exposure makes the picture darker |

The last check exists because a phone could report the requested values and still use its own.

## What the result means

| Result | Meaning for Luminance |
|---|---|
| The camera can be locked | MAUI is a safe choice on this phone. |
| This phone cannot do everything | The phone itself does not offer what failed, so no app can do better. Without a manual exposure, Luminance would lower the automatic one and hold it. |
| The test found a problem | The phone promises what failed, but the app did not get it. The reason has to be found before MAUI is chosen. |
| No clear answer yet | One point could not be checked, usually because the picture was too dark or too bright. |

## Building

The app needs the .NET 11 SDK with the `maui-android` workload. With a phone connected by USB:

```bash
dotnet build CameraTest/CameraTest.csproj -c Release -t:Run
```

The rules behind the result have tests that need no phone:

```bash
dotnet test CameraTest.Tests/CameraTest.Tests.csproj
```

`CameraTest/Platforms/Android/LockedCameraScenario.cs` holds the part that the Luminance app can reuse. It adds the fixed settings to the camera view of the .NET MAUI Community Toolkit, which has no settings for them.
