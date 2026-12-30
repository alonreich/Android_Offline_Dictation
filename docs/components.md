# Components

One app, one process, two layers. `OfflineDictation.Core` decides, `OfflineDictation.Android` draws and talks to the phone. Core never knows Android; it reaches the phone through three interfaces: `IDictationPlatform`, `IVoiceNotePlatform`, `ISetupPlatform`.

## What runs, and when

| Part | Runs | Job | If it fails |
| --- | --- | --- | --- |
| `DictationService` | Always, while its accessibility switch is on | Bubble, dictation box, T icons, voice note box, arrow | The user has nothing. `Guard` must notice |
| `GuardService` | Always (sticky) | Exists so that Android starts the app again after a kill, then looks at the bubble | `GuardJob` looks within 15 minutes |
| `GuardJob`, `GuardReceiver` | Every 15 minutes; after a phone restart or an update | Same look | Next round |
| `MainActivity` | Only when opened | One problem at a time, settings, folder question | |
| `ShareActivity` | A moment, on Share | Hands a recording to `DictationService`, or lets it wait in `SharedRecordings` | Opens setup when the bubble is off; the recording opens when the bubble is back |

## Dictation

Bubble tapped → `OpenBox` → `DictationViewModel` → `MicSource` (100 ms chunks) → `DictationSession` (queue, speech thread, model from `SpeechModels` inside `CarefulSpeech`, which decides when a piece of speech ends) → `Draft` (commands, tidying) → `BoxState` → drawn by `DrawBox`.
Insert → `InsertRules` decide → `InsertWriter`: text goes in through the accessibility input connection → read back to be sure.

## Voice note

T tapped → `WhatsAppNotes` reads time, length and day from the screen → `VoiceNoteFinder` matches the file → `SoundFile` decodes → `VoiceNoteViewModel` → quick text → `AccurateModel` improves it.

## Setup and repair

`PhoneFacts` reads the phone → `SetupViewModel.Describe` lists the problems → `MainActivity` shows the first → **Fix it** opens the phone's page → `HelpFix` looks every 0.25 s, `PhonePath` finds what to tap, `PointerView` draws the arrow → back by itself when it is right.
Bubble gone → `Guard.Check` → `Guard.Repair`, or an alert.

## Installer

`Install.cmd` → `Install-App.ps1` → profile from `phone-profiles.json` → settings over USB → taps where the app's arrow points → kill test → result in `_bench/install/report.json` and `known-phones.json`.

It listens to these log lines of the app. **Change them only together with the script:**

| Log line | Meaning |
| --- | --- |
| `guide at X Y` | The arrow points here |
| `guide at nothing` | Nothing to tap on this page yet |
| `guide: already on` | The switch on the page is on; do not tap |
| `setup problems=[...] on=[...]` | What is still wrong, and which options are on |

It also uses the start extras `fixNow` and `askFolder` of `MainActivity`.
