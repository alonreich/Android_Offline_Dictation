# Installing on any phone

People: connect the phone by USB, double-click `Install.cmd`, and look at the phone when the window says so.

`developer_tools/Install-App.ps1` does everything in this order. It can be run again at any time; what is already right is left alone.

| Step | How | If that fails |
| --- | --- | --- |
| Find the phone, pick its profile | `adb`, maker, system version; with debugging off, the USB maker number | Steps for that make to turn on USB debugging |
| Keep it awake | The phone's own "stay awake" setting; put back at the end | One unlock by the user |
| Build and install | Rebuilds when the code or the Hebrew model is newer than the app file, then looks inside it (`Check-Release.ps1`) | Steps for that make's USB blocker. Never uninstalls |
| Speech files | `Copy-SpeechFiles.ps1`, by size. A file is called `.part` until all of it has arrived, so the app never uses half a file | Reported |
| Microphone, notifications, self-repair, battery | Over USB, each read back | Steps for the switch in Developer options |
| Blue bubble | Over USB. Other apps' accessibility services are kept | Steps |
| Auto-start (Xiaomi), voice note folder | The app's arrow finds the button, the script taps it. The app itself never taps | Steps with the same arrow |
| Proof | Kills the app and waits for the bubble; then asks the app itself for its open problems | Opens that make's auto-start page and tests again |

A walkthrough looks at the phone every 2 seconds, goes on by itself, and opens the page again every minute. `-NoTap` shows the walkthrough also where the script could tap by itself.

The script never switches off Samsung's Auto Blocker or Android's Advanced Protection by itself. They protect the user, so the user decides.

## AI AGENT: follow every installation

1. Keep the phone awake ([README.md](README.md#ai-agents-do-this-first-every-time)).
2. Look first: `powershell -File developer_tools/Install-App.ps1 -Agent -ProbeOnly`. Read the `CHANGED` lines: they compare the phone with the last good installation on that model (`developer_tools/known-phones.json`).
3. Run it: `powershell -File developer_tools/Install-App.ps1 -Agent`. It never waits for a person. Exit code 0 means ready.
4. Read `_bench/install/report.json`. For each step with `ok: false`, look at its picture in `_bench/install/` and at the phone (`screencap`, never `uiautomator dump`).
5. **Repair the script, not only the phone.** Then run it again until it ends with `READY`:

| What changed | Where to repair |
| --- | --- |
| Auto-start page moved, or a new make | `startPages` in `developer_tools/phone-profiles.json`. Find it: open the page by hand, then `dumpsys activity activities` and look for `topResumedActivity` |
| A button has a new name or id | `Stops` in `OfflineDictation.Android/PhonePath.cs` |
| A maker's words or menus moved | `debugging`, `blocked`, `startSay` in the profile |
| WhatsApp elements were renamed | [voice-notes.md](voice-notes.md#t-icons) |

6. Only what is still left goes to the user: run it without `-Agent`, which shows the walkthrough.

When a profile finishes on a real phone, set its `tested` to `true`. Never do that without a real phone.

## Xiaomi: two records of auto-start

Xiaomi's page keeps its own on/off record beside Android's (appop 10008), and they can disagree. Tapping a switch that is on turns it off, and then Xiaomi stops the app **and removes its accessibility service**. So the arrow never points at a switch that is on (`PhonePath.SwitchOn`), and the script then sets Android's half over USB. To test auto-start being off, switch it off on the page, not with `appops`.

## Windows PowerShell and adb

adb writes normal messages such as "1 file pushed" where errors go. In a script with `$ErrorActionPreference = "Stop"` Windows PowerShell 5.1 ends at the first one. So scripts that call adb use `Continue` and look at `$LASTEXITCODE`.

## Tested

2026-12-29, Redmi Note 14 Pro+, HyperOS 3: battery, notifications, bubble, auto-start and folder were switched off first, and the script brought all of them back. An update takes about 20 s. On 2026-12-30 the copy script put four made-up files on the phone in one run. **Not tested:** every blocked-USB walkthrough.

2026-12-30, the same Redmi: updated from 0.3 to 0.6 and then 0.7, one run each, bubble back 2 s after a kill, the three other accessibility services still on. With the test build: Copy, the red X, closing for the notifications and for Home, dictation in both languages with Insert, streamed shares, and a 7.5 s Hebrew clip improved after 30 s.

2026-12-30, Galaxy S25 Ultra (SM-S938B), Android 17, One UI 9: a first installation, with all speech files (1.6 GB), reached `READY` in one run with no help beyond allowing USB debugging. The bubble was back 2 s after a kill, so the page "Never auto sleeping apps" was not needed or opened. Later updates, up to version 0.6, took one run each.

## Samsung

What the installer found and did on that phone (profile `samsung`, variant "One UI 9 or newer"):

| Topic | Result |
| --- | --- |
| USB debugging | The user allowed this computer on the phone. If it cannot be switched on, Auto Blocker must be off first |
| `ro.build.version.oneui` | `90000`. The first digits are the One UI version |
| Permissions, battery, accessibility service | All over USB, no extra switch in Developer options |
| Voice note folder | The script tapped where the app's arrow pointed |
| Auto-start | Samsung has no such switch, so there is no step for it |
| Other accessibility services | Kept running |

The app itself, on the same phone: Hebrew and English dictation of a public test clip each without a mistake, Insert, a shared recording, Improve, and T icons in a real WhatsApp chat tapped by the user.

Only these two: Xiaomi with HyperOS 3 and Samsung with One UI 9. The other profiles come from public sources and have never run on a real phone. The kill test and the app's own answer still show whether such an installation really works.
