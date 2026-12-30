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
- The bubble's place in a real WhatsApp chat, and sharing a real recording. Only our own test page was used.
- `Install.cmd` on makes other than Xiaomi and Samsung, and on Samsung with One UI 8 or older.
- Leaving a real WhatsApp chat for another chat or the chat list with a transcript open, and turning the phone. Notifications, Home and the test page were checked on the phone.
- Why WhatsApp showed no date label on the Galaxy S25 Ultra: other names, or none on the screen.
- Samsung over days: whether One UI puts the app to sleep, and the walkthrough for "Never auto sleeping apps". Only the kill test ran.
- TalkBack, and changing the click volume with a keyboard.
- Drawing the day list and the voice note box still takes longer than 16 ms on the screen thread, but no longer inside a tap: in the test build seven day taps, two page changes and the closes were all within the limit. The first tap on the bubble after an update took 92 ms once. Since the box is drawn before the tap, five first taps took 8 to 12 ms in the test build; one later tap took 23 ms. The time a real recording takes to open was not measured.
- Seen in unit tests only: "Restarting the bubble…" and what follows a failed repair, and the model that stays away after a lock.
- The message that the Hebrew model is missing was seen in a build; signing with a key named by the environment variables was built and compared, not tried on another computer.
- Seen in code and unit tests only: the wrong-folder message, the order of the grey-switch help, the file names during a speech file copy, a share while the bubble is off, a share that is dropped by locking or by waiting too long, a share while the text waits behind the bubble, the tap on the alert, and a remembered day after closing a note.
- Whether WhatsApp in Hebrew shows hidden direction marks in its times, or short months such as "דצמ׳". Both are read, but only made-up labels were tested.
- The Hebrew arrow in the setup steps ("← Offline Dictation"): unit test only, because the notification shows only while the bubble is off.
- The alert card and the folder card after the change of 2026-12-30: they share the code of the day card, which was checked on the phone.
- Seen in unit tests only: a retry after a change from English to Hebrew or back, spaces after brackets and dashes, a retry in another field, many retries, a discard during Insert, the missed-words warning, the loading text after a lock, Undo after speech stopped, and a failed share while the bubble is off.
- Seen in unit tests only, with made-up recordings: which file is chosen between one on time and one downloaded late, the length of a paused note, the second advice, a file that cannot be read, "Copied so far", and a decoder stopped by a lock. What WhatsApp shows beside a paused note was not looked at, nor how close its length is to the file's (0.15 s is allowed; a larger difference would make T ask "Is it this one?").
- Seen in unit tests only: retries in fields that change line breaks (no real web field was tried), a line break inserted alone, capitals after a pause, and a lock or another app during an early Insert or while late words are coming.
- English "new line", "comma" and "question mark" with a live voice and in a noisy room. Computer voices were tested on the computer, and one recording of them on the phone ([models.md](models.md#pauses-and-spoken-marks)). In loud noise the English model fails.
- Whether TalkBack reads the ↵ sign as "New line", and the battery cost of reading short sounds again.
- Sharing from a real app that streams. Only the made-up one of the test build was used.
- A real Bluetooth or USB keyboard. The bubble was checked with one simulated over USB (`adb shell hid`).
- Whether the message fields of two real WhatsApp chats give different view numbers. Only our own test page was used.

## Battery test

Start: 2026-12-29 18:52, battery 70%, 30.3 C, estimated use by the app 52.4 mAh of 5110 mAh, all testing included. "Time on battery" was 2d 20h 19m 3s 413ms. The phone was still on USB, so the test counts from when it is unplugged and used normally. The app was reinstalled and tested on the phone until about 19:55 that evening, so **start this test again** before using its numbers.

After a day, run `adb shell dumpsys batterystats` and compare the line `UID u0a305` (the app's id on this phone). Its count starts again after a full charge, so note the "Time on battery" line too.
