# Phone: setup screen, locking, battery, Xiaomi

## When the phone kills the app

What happened on 2026-12-29: the app's card was swiped away in recent apps. HyperOS killed the app in spite of its padlock. Android then marked the accessibility service as **crashed** and never started it again, while its switch still said On. Nobody was told. Two causes together: Xiaomi kills an app whose card is swiped away, and with Autostart off it refused to start it again ("Reject RestartService" in the log).

| Protection | Where |
| --- | --- |
| No card in recent apps, so there is nothing to swipe away. "Clear all" does not kill it either | `ExcludeFromRecents` on `MainActivity` |
| With Autostart on, HyperOS starts the app and its bubble again in about 3 s. So Autostart is a **required** setting | `SetupStep.Autostart` |
| The guard looks after a restart of the app, after the phone starts, after an update, when the service ends, and every 15 minutes | `GuardService`, `GuardReceiver`, `GuardJob` |
| Repair: take the service out of the enabled list, wait 4 s, put it back. One second is too short | `Guard.Repair` |
| No permission to repair, or it failed: the alert "The blue bubble stopped. Tap to fix it". The tap starts the fix | `Guard.Check` |
| Text that was not inserted is kept for a day and comes back in the next box | `DictationService.Keep` |

- `WRITE_SECURE_SETTINGS` is given over USB (`Allow-SelfRepair.ps1`). User decision: used only to repair the bubble, only while the user has it switched on, never to switch it on the first time.
- While the guard repairs, the setup screen says "Restarting the bubble…" and **Fix it** is off. If the repair fails, the phone's own page opens, and opening the screen again does not start another repair (`Guard.State`, `SetupViewModel.FixBubble`).
- Never repair by disabling and enabling the component: that switches the bubble off.
- Going offline does not matter to the app. Airplane mode, mobile data and Wi-Fi were switched off and on while it ran: same process, bubble still there.

## Setup screen (`SetupViewModel`, `PhoneFacts`)

- One problem at a time, with one button, **Fix it**. Settings and the test field show only when nothing is wrong.
- Every problem is read from the phone, again every second while the screen is in front. Never ask the user to confirm a setting. What cannot be read is not shown as a problem.
- Order: microphone, alerts (notifications), bubble (accessibility), battery, Autostart.
- T icons and folder access are two separate switches, not problems. "Bubble side" moves the bubble left or right for people who cannot drag.

## The guide (`HelpFix`, `PhonePath`, `PointerView`)

- **Fix it** opens the phone's page, and a green ring with "Tap here" follows the next thing to tap, page by page. It looks every 0.25 s, for 3 minutes at most, and stops when the user goes elsewhere.
- The moment the setting is right, our screen comes back. When the fix began in a chat, the chat comes back.
- It never taps. In the long Autostart list it scrolls to the app by itself.
- Things are found by id, or by the phone's own word for them in its own language, never by position. The last thing to tap is first in each list in `PhonePath`.
- Android hides its permission question and pages from accessibility services. There the guide only names the buttons: Tap "While using the app".
- While the bubble is off the app cannot draw over other apps. The steps come as a silent notification that returns every 8 s and changes with the switch (`Guard.LeadToSwitch`). On Xiaomi's red page: tick the box, wait 10 s, OK.
- Battery: "No restrictions" puts the app on Android's battery allowlist, which the app can read. The page can show it as ticked while it is not true; the guide then points at Battery saver first.

## Alerts on the bubble (`DictationService.Alerts.cs`)

- The settings are checked when the bubble appears. If one is wrong, tapping the bubble shows a card with **Fix it** and **Not now** before the box. No microphone: every time. Anything else: at most once a day.

## Only if the bubble disappears

HyperOS can freeze the service in the background (`cgroup.freeze` = 1, GreezeManager). Then allow, in this order: battery allowlist, `RUN_ANY_IN_BACKGROUND`, Autostart, background start (appop 10021), the `active` bucket. Open the app once afterwards to thaw it. The setup screen covers only the battery allowlist and Autostart.

## Locking (`DictationService.Lock.cs`)

- Screen off or keyguard means locked. The box is hidden but kept, the bubble and icons are removed, dictation pauses, voice note work stops, and models are freed after about 3 s. A shared recording that was waiting is dropped.
- Every window change also asks the phone whether it is locked, so a missed broadcast cannot leave the app open.
- Unlocking brings the same box back. A voice note continues from the part it had reached. The microphone stays off until Resume.

## Idle and battery

- Nothing polls while idle, except the guard: one look every 15 minutes that ends at once when the bubble is there. The guide and the setup screen look only while they are in front.
- Listening stops after 60 s without words, and always after 10 minutes, with a warning 30 s before, so a television cannot keep it on.
- A paused box lets go of its model after 1 minute, and the model is freed 2 minutes later.
- The microphone is off whenever the box is closed.
- The screen is kept on only while listening or while working on a voice note.

## Samsung

Tested for one evening only: the bubble comes back 1 to 2 s after a kill, with "no battery restrictions" set over USB. Whether One UI puts the app to sleep after days is open ([open-checks.md](open-checks.md)).

## Xiaomi cleanup

- The padlock in recent apps is no longer needed or asked for. It did not protect against swiping the card away.
- The phone also cleans up 5 minutes after locking. The app keeps running through that.
