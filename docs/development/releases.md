# Versions and releases

Firmware and app belong together, so they have one version. This document describes where it stands,
what GitHub does with a pull request, and how a version is published.

## The version

The version is the only content of [`version.txt`](../../version.txt) in the root folder, for example
`0.2.1`. Both builds read this file, and both stop with a message if it is missing or malformed. To
raise the version, change this one line in a pull request.

The firmware carries the version in the names of its files, and its page and the app show it. Android
needs a second number for the app, the version code: a whole number that has to grow with every
version. The build calculates it as major × 1,000,000 + minor × 1,000 + patch, so 0.2.1 has the code
2001. Minor and patch can therefore go up to 999.

## The four workflows

| Workflow | Runs | Result |
|---|---|---|
| `Controller-Build` | for pull requests that touch the firmware, and by hand | the tests, and the firmware as a file of the run |
| `Client-Build` | for pull requests that touch the app, and by hand | the tests, and the app for a trial as a file of the run |
| `Controller-Release` | for a pushed tag `v*`, and by hand | the firmware in the release of this version |
| `Client-Release` | for a pushed tag `v*`, and by hand | the app in the release of this version |

A change of `version.txt` or of `shared/` starts both builds. The files of a run are on its page, under
*Artifacts*. Both workflows of a part build it with the same steps, which are in
[`.github/actions`](../../.github/actions), so a pull request also shows whether a release can be built.

Do not make the two builds required for merging in the settings of GitHub. They do not run for a pull
request that touches neither part, for example one that only corrects a document, and GitHub would wait
for them without end.

## Publish a release

Before the first release of the app, a [key](#the-key-that-signs-the-app) has to be created and stored.

1. Raise `version.txt` in a pull request and merge it, unless the version in it is still unpublished.
2. Start both release workflows for `master`. Either push the tag of the version, which starts both:

   ```sh
   git switch master
   git pull
   git tag v0.2.1
   git push origin v0.2.1
   ```

   Or open *Actions → Controller-Release* on GitHub and press *Run workflow*, then do the same with
   *Client-Release*. The tag is then created with the release. One part can also be published alone.
3. Look at the release *Luminance 0.2.1* when both runs have ended. The first run creates it, the second
   one adds its files.

Each run checks three rules before it builds anything, and says what to do if one of them is broken:

- A pushed tag consists of `v` and the version in `version.txt`.
- All files of a release come from the same commit. If only one part has been published and `master`
  has moved on, start the other workflow from the tag: in the menu of *Run workflow*, choose `v0.2.1`
  under *Tags* instead of `master`.
- A published file is never replaced. An error in a release is corrected with the next version.

Publishing is the last step. A run that fails earlier leaves nothing behind and can be repeated. Only an
upload that breaks off half way may leave one of the two firmware files in the release; delete it there
before you repeat the run. The setting *Enable release immutability* of the repository has to stay off,
because the second workflow adds its files to a release that is already published.

## The key that signs the app

Android installs a new version over an old one only if both are signed with the same key. All releases
therefore need one key that never changes. It must not be stored in this repository, which everybody
can read, because phones would accept any app signed with it as the next version of Luminance. GitHub
keeps it in two secrets, and `Client-Release` stops at once if they are missing.

The key is created once, in a folder outside the repository. This needs the
[GitHub CLI](https://cli.github.com), signed in with `gh auth login`, and `keytool`, which is in the
folder `bin` of every JDK. If the shell does not find it, give its full path.

```powershell
# PowerShell
keytool -genkeypair -storetype PKCS12 -keystore luminance.keystore -alias luminance -keyalg RSA -keysize 4096 -validity 10000 -dname "CN=Luminance"
[Convert]::ToBase64String([IO.File]::ReadAllBytes("$PWD\luminance.keystore")) | gh secret set LUMINANCE_KEYSTORE --repo BohdanRomaniuk/Luminance
gh secret set LUMINANCE_KEYSTORE_PASSWORD --repo BohdanRomaniuk/Luminance
```

```sh
# Unix shell
keytool -genkeypair -storetype PKCS12 -keystore luminance.keystore -alias luminance -keyalg RSA -keysize 4096 -validity 10000 -dname "CN=Luminance"
base64 < luminance.keystore | gh secret set LUMINANCE_KEYSTORE --repo BohdanRomaniuk/Luminance
gh secret set LUMINANCE_KEYSTORE_PASSWORD --repo BohdanRomaniuk/Luminance
```

The first command asks for a new password, the last one for the same password again. Afterwards keep
`luminance.keystore` and its password in a safe place, for example in a password manager, because GitHub
never shows a stored secret again. Without this key no installed app can be updated: everybody would
have to uninstall it before the next version.

An app that was built by hand or for a pull request is signed with another key. Uninstall it before you
install a release, and the other way round. Only its list of trees is lost, because the map, the
pictures and all settings are stored on the controller.
