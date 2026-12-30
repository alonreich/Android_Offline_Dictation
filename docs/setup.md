# Build, test, install

## Needs

- .NET SDK 11.0.100 (`global.json`) with the Android workload.
- Android SDK and JDK in `_tools/android-sdk` and `_tools/jdk`; used automatically when present (`Directory.Build.props`).
- A phone with Android 13 or newer, arm64 only.
- `adb`. The scripts use `_tools/android-sdk/platform-tools/adb.exe` unless `-Adb` is given.

Warnings count as errors, also those of the packaging tools.

## Commands

To install on a phone, use `Install.cmd` or [install.md](install.md). The single commands:

```
dotnet test OfflineDictation.Tests/OfflineDictation.Tests.csproj
dotnet build OfflineDictation.Android/OfflineDictation.Android.csproj -c Release -o _bench/real -t:Rebuild
adb install -r _bench/real/com.offlinedictation.app-Signed.apk
```

`dev_build.cmd` runs the build line above and then `developer_tools/Check-Release.ps1`, which looks into the app: speech files inside, nothing of a test build. The installer does the same check. The tests in `test/` guard bugs that were fixed; they belong to the same test project.

Always use `-t:Rebuild` (about 20 s). A build on top of an older one can give an app that crashes at start ("Invalid compressed assembly descriptor index").

Test build: add `-p:TestAudio=true` and use another output folder. Never leave it on the phone for real use:

- The microphone is replaced by `test.wav` in the app's phone folder. Use a small file to time things: a file of many MB causes `slow button` lines of its own.
- A T icon appears on the Settings search page and opens a made-up day list, so no private chat is needed. Its third and fourth recordings are of one day, on two pages; every second tap shows two of today. Its days open `share-he.ogg` and `share-en.ogg` from the same folder.
- It has a made-up sharing app (`TestShare`): `adb shell am start -n com.offlinedictation.app/.ShareActivity -a android.intent.action.SEND -t audio/ogg -d U --eu android.intent.extra.STREAM U`, where U is `content://com.offlinedictation.app.testshare/` with `stream`, `slow` or `broken` behind it.
- `adb shell am start -n com.offlinedictation.app/.MainActivity --ez password true` turns the test field into a password field, and `false` turns it back. Never force-stop the app: Android then switches the bubble off.

## A new release

Raise `ApplicationVersion` by one and change `ApplicationDisplayVersion` in `OfflineDictation.Android.csproj`. The phone shows them, and `Install-App.ps1` writes the version that is on the phone into `report.json` (`app`).

## The signing key

Android accepts an update only when it is signed with the same key as the app on the phone. Today that is the key .NET made by itself on this computer: `%LOCALAPPDATA%\Xamarin\Mono for Android\debug.keystore`. If it is lost, or on another computer, the app cannot be updated: it must be uninstalled, which deletes its settings and speech files.

- **Back it up (the user does this, an agent never copies it):** keep a copy of that file in a safe private place, such as an encrypted drive or a password manager. Never in this folder, in git or in a release.
- **Build with it elsewhere:** set these four environment variables, all of them, and build as usual. Without them the computer's own key is used; with only some of them the build stops.

| Variable | Value |
| --- | --- |
| `OFFLINE_DICTATION_KEYSTORE` | Full path of the key file |
| `OFFLINE_DICTATION_KEY_ALIAS` | Name of the key in the file |
| `OFFLINE_DICTATION_STORE_PASS`, `OFFLINE_DICTATION_KEY_PASS` | The passwords. The signing tool reads them itself, so they are in no command line or log |

- **Is it the same key?** Compare the SHA-256 line of `apksigner verify --print-certs` for both apps. `adb install -r` refuses another key and changes nothing.
- A real release key would need an uninstall on every phone, so it was not made.

## Working on the phone

- Keep it awake first: [README.md](README.md#ai-agents-do-this-first-every-time).
- After a **first** install run `developer_tools/Allow-SelfRepair.ps1` once, then `Copy-SpeechFiles.ps1`. An update keeps both; uninstalling loses both.
- After every install open the app and check that it says **Ready**. Do not switch auto-start off with `appops` for a test ([install.md](install.md#xiaomi-two-records-of-auto-start)).
- Never use `uiautomator dump`: it disconnects accessibility services. Use `screencap`.
- Tests can stop the user's **other** accessibility services. Compare `adb shell dumpsys accessibility` (Bound, Crashed) before and after. To restart one: take it out of `enabled_accessibility_services`, wait 4 s, put it back. Change nothing else in that list.
- To test a kill: `pm revoke`, then `pm grant` the microphone. The bubble must be back within about 6 s.
- Leave the phone as it was: real build, test files removed, every changed setting restored.
- Never open the user's chats or recordings, and never accept Xiaomi's red warning page for them.

## Files git does not hold

| Files | Place | If missing |
| --- | --- | --- |
| Live Hebrew: encoder, decoder, joiner (`.onnx`) | `OfflineDictation.Android/Assets/he/` | Restore before building: the app unpacks them from its own package. The build stops and names the missing ones |
| Live English | `speech-files/en-1/` | No English |
| Accurate Hebrew | `speech-files/he-accurate-1/model.gguf` | No Improve |
| Language detector | `speech-files/lang-1/` | Every voice note is read as Hebrew |

**To get all four** (1.6 GB, from their publishers, every file checked against the one this app was tested with):

```
powershell -ExecutionPolicy Bypass -File developer_tools/Get-SpeechFiles.ps1
```

When a model changes, change its address and checksum in that script, and its line in [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md).

`tokens.txt` for Hebrew and `lib/arm64-v8a/libaccurate.so` are not ignored by git. The build steps for `libaccurate.so` (from `Native/accurate.c` and transcribe.cpp) are **not recorded**. When it is built anew, put its new hash in `Check-Private.ps1`. Model names are in [models.md](models.md).

After a first install or a reinstall, run `developer_tools/Copy-SpeechFiles.ps1`. It copies `speech-files/` to `/sdcard/Android/data/com.offlinedictation.app/files/`. Uninstalling the app deletes them there. The folders need `chmod 755`, which the script sets, or the app cannot read them.

`_bench/`, `_tools/` and `speech-files/` are local only. A fresh copy from git cannot be built into a working app before `Get-SpeechFiles.ps1` has put the Hebrew live model back.

## The repository is public

`Android_Offline_Dictation`, branch `main`. What is pushed once can be copied by anyone and cannot be taken back, so the check **before** the push is the one that counts.

After every fresh clone, once: `git config core.hooksPath .githooks` and `git config user.name "Dev User"` and `git config user.email dev@example.com`.

| When | What checks |
| --- | --- |
| Commit and push | `.githooks`: `Check-Private.ps1` (only known kinds of files, no sound, keys, e-mail addresses, phone numbers or user folders) and the user's own `ai-sanitize`. If either cannot run, nothing is sent |
| At GitHub, before it accepts a push | Push protection: known kinds of keys and tokens |
| After every push, in every pull request, every week | `leak-check.yml`: `Check-Private.ps1` and gitleaks over the whole history |

- Never use `--no-verify`. A wrong alarm is repaired in `Check-Private.ps1`, in the open.
- Something did get out? Treat it as known to everyone: change the key or password first, then clean the history.
- The app, its signing key and recordings never go into git. Sharing a built app: [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md).
