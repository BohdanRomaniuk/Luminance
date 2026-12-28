Firmware for the controller and the app for Android phones, both in version {version}.

| File | What it is for |
|---|---|
| `Luminance-{version}.apk` | The app, for phones with Android 7 or later. |
| `Luminance_{version}.bin` | The firmware for a controller that runs Luminance already: choose the file on its page, under *System*. A board that runs WLED takes it too, on its update page with *Ignore firmware validation* ticked. |
| `Luminance_{version}_full.bin` | The firmware for an empty board, to be written over USB at address 0. |

The two parts are built separately. If a file is missing under *Assets*, that part has not been released in this version yet.

The README of this version describes [the hardware](https://github.com/{repository}/blob/v{version}/README.md#hardware) and [the first steps](https://github.com/{repository}/blob/v{version}/README.md#getting-started), the README of the firmware [how to install it](https://github.com/{repository}/blob/v{version}/controller/Firmware/README.md#build-and-install). An app that you have built yourself or taken from a pull request has to be uninstalled before this one can be installed.
