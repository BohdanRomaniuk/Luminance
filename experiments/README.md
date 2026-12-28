# Experiments

The work on the application began with the three programs in this folder, written on 6 and 7 November
2022. They are kept as they were and are neither built nor maintained. The present application in
[`client/`](../client/README.md) was written anew in December 2026.

| Folder | What it tried |
|---|---|
| [`Luminance/`](Luminance) | An application in .NET MAUI for Android and iOS. One of its four tabs shows what the camera sees, with a button for the other camera and one for the torch. The other three contain only the text of the template. The camera also delivers single pictures of 640 × 480 points, but nothing evaluates them |
| [`TernaryPatternSharp/`](TernaryPatternSharp) | A search in C# for 100 series of eight digits from 0 to 2, one for each LED. The digits are drawn at random. A series is discarded if two successive digits are equal, if it agrees with the previous series in any place, or if it exists already |
| [`TernaryPatternCpp/`](TernaryPatternCpp) | The same search in C++, for 150 series. Each one is built digit by digit from the previous one, so that only repetitions have to be discarded |

**Camera.** The camera view of 2022 was taken almost unchanged from the library
[ZXing.Net.Maui](https://github.com/Redth/ZXing.Net.Maui) by Jonathan Dick. This concerns the whole
folder `CameraView` and, in `Platforms`, the files `CameraManager.cs`, `FrameAnalyzer.cs` and
`CaptureDelegate.cs`. They are subject to the MIT licence of the library, whose text is in
[`LICENSE-ZXing.Net.Maui.txt`](Luminance/LICENSE-ZXing.Net.Maui.txt). The present application contains
nothing of this code. It uses the camera view of the .NET MAUI Community Toolkit instead, and
[`LockedCamera.cs`](../client/src/Luminance.App/Platforms/Android/LockedCamera.cs) takes 1080p pictures
from it while exposure, sensitivity, white balance and focus are held constant. A version for iOS is
still to be written.

**Colour code.** Each digit stands for one of three colours, and an LED shows one colour in each
photograph. The series of 2022 are all different, but two of them may differ in a single place, so that
one misread colour can turn one LED into another. The present scan therefore uses words of the extended
ternary Golay code, which have twelve colours and differ from each other in at least six places.
[`GolayCode.cs`](../client/src/Luminance.Core/Code/GolayCode.cs) calculates them, and
[the protocol](../docs/protocol.md#6-the-colour-code) describes them.
