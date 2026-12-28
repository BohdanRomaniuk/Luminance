# Algorithms

This document explains the calculations of Luminance precisely enough to change them safely. Each
section names the files, the constants that matter, the reason for a value where the code states one,
and the tests that guard them. C# files are found in `client/src/Luminance.Core` unless another project
is named, C++ files in `controller/Firmware/lib/tree/src/tree`. Why a method was chosen is explained in
[`decisions.md`](decisions.md), the formats of messages and files in [`protocol.md`](../protocol.md).

## 1. The colour code

`Code/GolayCode.cs`, `Code/ScanSeries.cs`; guarded by `VectorTests`.

The scan shows 16 pictures for every view ([list](../protocol.md#6-the-colour-code)). In the twelve code
pictures every LED passes through a series of colours of its own. The series are made as follows:

1. Word *m* starts from the number 157 · *m* mod 729. The factor was found by a search; it gives
   neighbours on the string very different words.
2. The six digits of this number in base 3, the lowest first, are the first six symbols. The other six
   are the product of the digits with the matrix `A`, modulo 3. This is the extended ternary Golay code:
   729 words of twelve symbols, any two of which differ in at least six places.
3. In place *i* the symbol *s* becomes (`Sign[i]` · *s* + `Offset[i]`) mod 3, and 0, 1 and 2 mean red,
   green and blue. The distances remain the same, but every picture uses the colours in an order of its
   own. Two colours confused throughout then give no valid word, rather than that of another LED.
4. The 606 words that contain every colour at least twice come first in the table, the others after
   them. LED *n* receives word *n* of the table. The reading of the photographs relies on this order.

`Decode` compares the twelve symbols of a spot, some of which may be missing, with the words of all LEDs
on the string. The closest word is accepted if twice the number of wrong symbols plus the number of
missing ones is at most 3 (`Limit`): one wrong and one missing, for example, or three missing. The
distance of the words would permit 5. The code gives no reason for the stricter limit, but its effect
can be calculated: with 600 LEDs, 3 % of all possible series of colours are taken for a number; with two
wrong symbols permitted it would be 33 %.

A changed table concerns the application alone, because the controller only stores the pictures it
receives. Scans recorded before (`ScanRecord`) can then no longer be calculated again.

## 2. Matching photographs with pictures

`Scanning/Scanner.cs` in `Luminance.Device`, `Imaging/LightCheck.cs`; guarded by `ScanTimingTests`,
`LightCheckTests`, `LightLevelTests`, `TreeAreaTests` and `ScannerTests`.

A frame reaches the application after a delay that is unknown and changes from frame to frame. The
scanner therefore compares time stamps: the controller states by its own clock since when the LEDs show
a picture, and the camera by its own clock when the exposure of a frame began.

`CompareClocksAsync` relates the two clocks at the beginning of every view. The LEDs change from dark to
red, and the first frame in which they shine is looked for. It may have been half exposed when the light
arrived, so the frame after it counts. Its time minus that of the controller is the offset. A missed
frame can only make the offset too large, never too small; so the least offset of all views is kept.
Every picture is then taken from the first frame that began at *since + offset* or later.

A hand trembles, and lamps and windows then move in the picture. `LightCheck.Shines` must not take that
for the light of the LEDs, because the offset would be too small and every photograph too early. It
compares squares of 16 pixels. A square counts only if it is clearly brighter than every square within
two steps of it was in the dark, so the phone may move by 32 pixels, or 1.3 degrees, between the two
photographs. Five such squares are enough. In 96 simulated rooms with a tremble of 9 pixels this is never
mistaken, whereas a comparison pixel by pixel fails in three quarters of all rooms already at 2 pixels.
Something else may still light up at the wrong moment. An offset is therefore kept for the next views
only if the photographs taken with it could be read.

Every picture stays for at least 0.2 seconds (`LeastPerPicture`), for the safety of people with
photosensitive epilepsy ([decision 9](decisions.md#9-how-fast-may-the-pictures-change)). The firmware
enforces no limit. Every change of the LEDs therefore passes through `ShowAsync` of the scanner, which
waits until the time is over and sends a new brightness only together with the next picture
(`SafetyTests`).

The exposure of the camera is fixed, so the brightness of the LEDs is adapted to it, separately for each
colour (`AdjustAsync`). It begins at 20 of 255, for green at 12, because green looks brighter to a
camera. `LightCheck.Correction` examines the brightest quarter of the spots. If a typical one has more
than 40 burnt-out pixels (at a focal length of 1400 pixels), the value is reduced to a half or a
quarter; if its peak is below a quarter of what a pixel can take, it is raised by 1.5 to 4 times. After
at most six rounds the photographs are cut to the tree with a margin of 12 % (`AreaOfTree`).

## 3. From photographs to numbered LEDs

`Imaging/ViewReader.cs` and the files beside it, `Code/SpotColors.cs`; guarded by `ViewReaderTests`.

1. **Movement** (`Movement`). The spots of every photograph are compared with those of picture 8 in the
   middle. All pairs vote for a shift of up to 60 pixels, then a least-squares fit finds shift, rotation
   and scale. Below 0.3 pixels the phone counts as at rest. If no movement fits, the view is refused.
2. **Light of the room** (`PhotoStack`). For a phone at rest this is the dark picture. After a movement
   the dark picture cannot be aligned, because it shows no spots; the darkest value that each place ever
   had takes its part. This works because every LED leaves out each colour several times.
3. **Spots** (`SpotFinder`). A spot is a local maximum in the mean of the 15 lit photographs that is
   stronger than six times the noise. The noise is estimated from the picture itself and grows with the
   root of the room light.
4. **Colours** (`PhotoStack.ColorsAt`, `SpotColors`). The middle of a near LED is burnt out and white,
   so a circle grows from 3 to at most 12 pixels until it contains eight usable ones. How this camera
   sees the three colours is learnt from the 60 brightest spots. The pictures in one colour give the
   names, so that an exchanged colour order of the string corrects itself; the code pictures give the
   values. Each colour of a spot is separated into these three parts. The largest is the symbol, but if
   it leads by less than 0.3 of the light, the symbol counts as missing. `Decode` then finds the number
   of the LED. Of two spots with the same number the brighter one counts, the other is a reflection.
5. **Neighbours** (`StringCheck`). LEDs with neighbouring numbers are at most one piece of wire apart,
   and its length is taken from the photograph itself. An LED that is too far from more than 75 %, later
   50 % of its neighbours (up to four on each side) is removed. The worst go first, because next to a
   wrong LED the right ones look suspicious as well.

A view is refused if it shows fewer spots than a twentieth of the LEDs, or if less than 60 % of the
brightest spots can be read. For this a quarter as many spots as LEDs are examined, because about so
many hang free on the side of the viewer. If even these are unreadable, the photographs are at fault.

## 4. From views to positions

`Mapping/MapBuilder.cs`, `ConeGuess.cs`, `TreeSolver.cs`; guarded by `MapBuilderTests` and, from the
photographs to the stored map, by `CompleteScanTests`. All lengths are in heights of the tree. After
every view the map is calculated anew from all views.

1. **First guess for each view** (`ConeGuess`). The tree is taken for a cone as high and as wide as the
   lights in the photograph, seen by a phone whose inclination is known from gravity. Each LED is put
   where its line of sight meets this cone, at 0.88 of its radius (`TypicalDepth`), because LEDs hang a
   little inside the outline.
2. **Joining** (`Join`). An LED seen in two views has an angle on both cones, and the difference is a
   vote for the angle between the views. LEDs near the outline do not vote, because a small error in the
   picture is a large one round the tree there. Below five votes the turn measured by the phone counts.
   Opposite sides share no LEDs, so `ScanSession` asks for views at most a quarter turn apart.
3. **Joint calculation** (`TreeSolver`, bundle adjustment with the method of Levenberg and Marquardt).
   The unknowns are the position of every LED, position and direction of every camera, one focal length,
   and radius and slope of the cone. They are chosen so that every LED appears in the photographs as
   closely as possible to where it was seen. In each step the LEDs are eliminated from the equations,
   and a small system with six unknowns for each view and three common ones remains.
4. **Test.** An observation is doubted if it is off by more than four times the usual error
   (`Doubtful`). If more than half of the observations of a view are doubted, the view is left out and
   the rest calculated anew. An LED is measured if at least two observations are believed.

Every deviation is divided by the spread that is to be expected of it:

| Deviation | Spread | Purpose |
|---|---|---|
| Spot from its calculated place | 1.2 pixels for a bright spot, up to 12 for a faint one, at a focal length of 1400 pixels | Of a hidden LED only the needles near it are seen |
| LED from the cone | 0.06 | Gives a depth to an LED seen from one side, holds the trunk at *x* = *z* = 0, connects views that share few LEDs |
| Direction of gravity | 0.03; without a sensor 0.15 | Keeps the tree upright |
| Camera; focal length; radius and slope of the cone, each from its first guess | 0.15; 3 %; 0.1 and 0.15 | A weak hold |

Beyond three spreads an observation loses weight (function of Cauchy), so that one wrong LED does not
bend the tree. The calculation begins with a high tolerance, because the first guess may be far off, and
becomes strict step by step; at first only the cameras move, then the LEDs as well. At the end it
measures how exact the observations really were (`Roughness`, 1 to 8), because branches move and lenses
distort, and repeats the last step with this measure.

The first view is the front of the map. If that view was left out, the front is found from the next one
and the turn that the phone measured between them. A single view is not solved, because it does not say
how thick the tree is; the first guess remains, and the depth is marked as guessed. For four views the
tests demand a typical error below 1.5 % of the height and below 8 % for 90 % of the LEDs.

## 5. The string, and LEDs nobody has seen

`Mapping/LedString.cs`; guarded by `LedStringTests` and `MapBuilderTests`.

The length of wire between two LEDs, estimated from the measured neighbours, serves three purposes:

- **Contradictions.** An LED that is farther from most of its neighbours (up to six on each side) than
  the wire permits loses its position; usually it was a reflection.
- **Depth.** An LED seen from one side is put on its line of sight where it best suits cone and wire. A
  deviation outwards is judged twice as strictly as one inwards, because no LED hangs in the air.
- **Gaps.** Between two known LEDs the missing ones are spread evenly in angle, height and radius. As
  the string may have run round the back, up to two further turns are considered, and the way that suits
  the wire is taken. Beyond the first and the last known LED the string climbs and winds on.

The height of the tree is the unit of the map, so one reflection below the tree would bend everything.
Only LEDs that were measured or confirmed by neighbours can therefore be the lowest or the highest one.

The reliability in the map is 100 for an LED seen from three or more sides, 90 from two, 60 from one.
For one that was never seen it falls from 40 to 5 with the number of places to the next known LED, and
from the fifth place on the position counts as unknown.

## 6. Coordinates and the map

`Mapping/LedMap.cs` and `led_map.cpp`; guarded by `LedMapTests` and `test_map`.

The axes and the file are defined in [`protocol.md`](../protocol.md#4-the-map). From *x*, *y* and *z*
both programs derive what the effects use: `height` (*y* held between 0 and 1), `radius`, and `turn`,
the place round the trunk, which is 0 in front, 0.25 on the right and always less than 1. The map also
states the typical distance from an LED to its nearest one (`spacing`).

Without a scan `guess` assumes an even winding on a cone with a radius from 0.3 to 0.02; the number of
windings is a setting. LEDs beyond the end of a stored map count as unknown. LEDs switched off stay dark
in all effects, unknown ones only in pictures, texts and films, where a wrong place would disturb.

## 7. Effects

`effects.cpp`, `noise.cpp` and `Effects/Scenes.cs`, `Noise.cs`; guarded by `test_effects`, `test_engine`
and `EffectTests`.

The colour of an LED is a function of the clock of the effect, a random seed, the parameters and the
position; nothing is remembered from earlier pictures. `prepareScene` works out once per picture what is
the same for all LEDs, `effectColor` then the colour of each LED. In C# these are the constructor of a
`Scene` and its method `At`. Three rules prevent visible jumps:

1. **The clock starts again after 4096 seconds.** Everything that repeats does so a whole number of
   times in this period: patterns move by 1/2, 1/4, 1/8 … of themselves per second, noise by steps of
   1/16, because it repeats after 256. Single events such as a falling flake are numbered by `cycleAt`;
   the number and the seed give the random values. Only a running text may start again.
2. **What goes round the tree has a whole number of arms**, so that it closes at the back. Noise is
   taken at the position in space and closes by itself.
3. **Nothing is finer than the distance between LEDs.** Ripples, flakes and fireworks are at least 1.2
   to 1.4 times as wide as `spacing`.

The parameter `speed` changes the rate of the clock and not the pattern (`clockRate`), so that moving
the slider never causes a jump. Another effect blends in over `blendMs`, each with its own clock. If a
third one is chosen meanwhile, the one that is seen less at that moment gives way.

Preview and controller agree because both follow the same formulas line by line, with numbers of single
precision, the same integer function for chance (`hash32`) and the same map file. The tests of both
sides permit a difference of 0.1 of 255 from `shared/effects.txt`.

## 8. Brightness and current

`renderer.cpp`, `engine.cpp`; guarded by `test_engine` and `test_scan`.

All colours are amounts of light, because an LED gives half the light at half the value. Blending and
dimming are therefore plain multiplications, and the firmware applies no correction curve. Only
photographs (section 10) and screens (section 11) need one.

- **Fading** on and off takes 0.8 seconds. The level is squared, which looks even to the eye.
- **Rounding** (`toByte`). Between two steps some LEDs show the higher and some the lower one. Each LED
  has a fixed threshold, so that nothing flickers. Values below 0.5 stay dark.
- **Current** (`PowerModel`). 150 mA for the controller, 1 mA for each LED, and up to 55 mA more for
  each LED in full white, in proportion to the sum of the three colours. `PowerLimiter` immediately dims
  a picture that needs more than the supply can give. The brightness returns slowly, by a tenth of the
  missing part every 100 ms, so that an effect with short bright moments does not pump.
- **Scan.** Its pictures must not be dimmed one by one. `safeLevel` gives the highest value at which all
  LEDs together may show one colour.

## 9. Pictures and texts on the cone

`onPicture`, `sample`, `prepareText` in `effects.cpp`; guarded by `test_every_side_sees_the_same`.

A picture is not wound round the tree but seen flat from the front: *x* and *y* of an LED give its place
on it. Behind the tree left and right change places, so that it can be read from there too. *Around*
lays it round the trunk at the radius of half the height, and its edges meet at the back. With *all
sides* pictures and films stay large and turn once in 16 seconds, because several small copies would
melt into a band; a text enters a quarter turn further on in each run. The colour is blended from the
four nearest points. The built-in pictures are drawn boldly, because on a tree with 300 LEDs a line of
one point falls between them.

## 10. Own pictures

`Films/` and `film.cpp`; guarded by `FilmTests`, `FilmMakerTests`, `GifReaderTests`, `SketchTests` and
`test_film`. The web page repeats a simpler form of `FilmMaker` in `filmPoints()`.

About ten LEDs lie side by side in a picture, so a detail has to be about three of the 16 points wide to
be recognised. `FilmMaker` therefore makes a photograph coarse but clear:

1. The picture is reduced to 96 pixels on its longer side and converted to amounts of light.
2. The background is removed. This is either what is transparent or, if at least 60 % of the border are
   nearly equal, whatever has the colour of the border and is connected with it. The more even the
   border, the smaller the permitted difference (0.03 to 0.10), because a white beard on white paper is
   only told apart by its faint edge.
3. The picture is cut to the subject, in a film to the area that it needs in all frames together, and
   without a background to the square in the middle. The longer side receives 16 points (`UsualSide`).
4. A point counts if half of it is covered, in drawings of thin lines with less, or they would vanish.
   The brightest places are raised to full brightness (at most sixfold) and the colours strengthened by
   1.35, as pale ones turn white on LEDs. `ColorReducer` leaves at most 255 (median cut).

A film is in memory as a whole while it is shown and may therefore have at most 32 KB. Of a longer
animation every second frame is left out, repeatedly, and the times are added. `Film::at` adapts the
speed slightly, so that the film runs a whole number of times in 4096 seconds. `GifReader` puts the
frames of a GIF together as browsers do, which also show times below 20 ms as 100 ms. A damaged file
yields the frames before the damage.

## 11. The preview

`Preview/TreePainter.cs`, `TreeProjection.cs`, `ScreenColor.cs`; guarded by the tests of the same names.

`TreeProjection` shows the tree from a distance of three heights. `TreePainter` adds up the glow of all
LEDs as amounts of light, for LEDs at the back 35 % of it. Only the sum is converted for the screen:
first with a curve that approaches full brightness gently, then with the exponent 1/2.2. In this order
neighbouring LEDs melt together and the colours stay clean. `ScreenColor` converts single colours, as in
the controls (exponent 0.45), because the same numbers look too dark and too strong on a screen.
