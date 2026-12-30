# Offline Dictation

Offline Hebrew and English dictation for Android, plus reading WhatsApp voice notes. Works on the first phone: Redmi Note 14 Pro+ 5G (Snapdragon 7s Gen 3, 12 GB, Android 16, HyperOS 3, SwiftKey). Also installed and tested on a Galaxy S25 Ultra (Android 17, One UI 9, Gboard).

See the [local model names, sizes, and APK contents](../README.md#local-speech-models) and [manual installation instructions](../README.md#install-or-update).

Read this page, then only the page for your task.

## AI AGENTS: DO THIS FIRST, EVERY TIME

The phone is connected by USB. It locks after 30 seconds, and only the user can unlock it. So **before any phone work**:

1. Find it: `_tools/android-sdk/platform-tools/adb.exe devices` must show one line ending in `device`.
2. Start this **in the background** and leave it running: `powershell -File developer_tools/Keep-PhoneAwake.ps1`
3. Read its output. `awake`: go on. `LOCKED`: ask the user to unlock once. `NO PHONE`: ask the user to check the cable.
4. **Leave it running**, also between tasks and after your last answer. If your tool ends it, the phone still stays awake on USB through its own setting. Only when the user says the phone work is over: `Keep-PhoneAwake.ps1 -Stop`.

It switches on the phone's own "stay awake while charging" setting, which goes on working when the script or your session ends, and sends a wake key **and** an empty key every 10 seconds. The wake key alone does not stop the lock. Do not write your own version.

More phone rules: [setup.md](setup.md#working-on-the-phone).

## What is expected of you

- **Do it yourself.** Build, install, test and look at the phone. Ask the user only for what needs a person: unlocking, a cable, a security warning, a decision.
- **Done means seen working on the phone**, not only built. Say plainly what you did not test.
- **Repair the script or the app, not only this phone.** The next phone must work without you.
- **After every app change:** `dotnet test`, then `Install-App.ps1 -Agent` until it says `READY`.
- **Never let the bubble die in silence.** A change to `Guard`, the service, the manifest or the setup steps needs the kill test, which the installer runs.
- **Leave the phone as it was:** real build, test files gone, other apps' accessibility services still on.
- **This repository is public.** Never commit private data, and never go around the checks ([setup.md](setup.md#the-repository-is-public)).
- **Privacy:** never open the user's chats or recordings. Pictures of the phone stay in `_bench/`, which is not in git.
- **Update the page you made wrong**, in the same task. Move settled items out of [open-checks.md](open-checks.md).

| Task | Page |
| --- | --- |
| How the parts work together | [components.md](components.md) |
| **Install on a phone, any make** | [install.md](install.md) |
| Build, test, restore missing files | [setup.md](setup.md) |
| Dictation box, spoken commands, text rules, Insert, threads | [dictation.md](dictation.md) |
| T icons, Share, finding the right recording | [voice-notes.md](voice-notes.md) |
| Speech models, accuracy, speed | [models.md](models.md) |
| Setup screen, locking, idle and battery rules, Xiaomi | [phone.md](phone.md) |
| What is not proven or not decided | [open-checks.md](open-checks.md) |

File map: [../project_structure.txt](../project_structure.txt)

## Rules for every change

- Strictly offline: never add the `INTERNET` permission.
- The app must never die in silence. `Guard` repairs the bubble or tells the user ([phone.md](phone.md#when-the-phone-kills-the-app)).
- Every text the user sees goes through `Words.Get("English")` and has Hebrew in `Words.cs`; a test checks it. Colours come from `Look`.
- Few, short words. One thing to do at a time, and the screen moves on by itself the moment it is done.
- Never log dictated text, transcripts or chat content. Logs hold counts and times only.
- A locked phone shows nothing, hears nothing and runs no model.
- The app never sends a message, and never taps or plays anything in WhatsApp.
- The box never takes focus. It is an accessibility overlay with `FLAG_NOT_FOCUSABLE`.
- Slow work never runs on the screen thread. A button that takes over 16 ms is logged as `slow button`.
- `OfflineDictation.Core` has no Android types and is unit tested. View models live there (MVVM); Android code draws their state.
- Show messages with `DictationService.Say`, not toasts: the phone drops toasts when the app's notifications are off.
- Plain Android views, no Avalonia: it would load with the background service every time (user decision).
- .NET 11, C# 15, CoreCLR. Native AOT is experimental on Android, so it stays off, but code stays trim-safe.

