# Open checks

## Not decided

- **"נקודה פסיק" as `;`.** The user has not confirmed this one.

## Not proven

- A full day of battery use, and heat during long dictation. Heat control is not built.
- English with a live voice, and in WhatsApp. Only a recording of the user was tested.
- How right-to-left lines that start with an English word look in WhatsApp. The app adds the direction mark.
- Everyday accuracy: only two of the user's own clips were tested, without a written transcript.
- The published error rates of the quantized model files, which were converted by a third party.

- Switching the bubble on past Xiaomi's red warning page: only the user may accept it.
- A restart of the phone with the guard, and the guard's own 15 minute timing. The repair itself was tested by starting the job by hand.
- Lock and unlock after the changes of 2026-12-29: needs the user to unlock.
- The new T icon size and the bubble's place in a real WhatsApp chat, and sharing a real recording. Only our own test page was used.
- `Install.cmd` on any phone other than the Redmi, and as a first installation on an empty phone.
- TalkBack, and changing the click volume with a keyboard.
- Opening the box takes 30 to 50 ms on the screen thread; the rule is 16 ms.

## Battery test

Start: 2026-12-29 18:52, battery 70%, 30.3 C, estimated use by the app 52.4 mAh of 5110 mAh, all testing included. "Time on battery" was 2d 20h 19m 3s 413ms. The phone was still on USB, so the test counts from when it is unplugged and used normally. The app was reinstalled and tested on the phone until about 19:55 that evening, so **start this test again** before using its numbers.

After a day, run `adb shell dumpsys batterystats` and compare the line `UID u0a305` (the app's id on this phone). Its count starts again after a full charge, so note the "Time on battery" line too.
