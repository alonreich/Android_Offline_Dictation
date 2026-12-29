# Dictation

## Box and keys

| Topic | Rule |
| --- | --- |
| Bubble | Just above the text row. Can be dragged, and stays where it was put. Not shown on password fields |
| Box | 86% of the width, 60% of the height (80% with big text), centred. Stays until Insert or Close. Two rows of 48 dp keys below the text; one row when the phone is on its side. Drawn again, with its text, when the text size, language or dark mode changes |
| Language | HE / EN switch in the dictation box, always visible, different colours. Switching adds a space |
| Typos | Fixed in WhatsApp after Insert. The box is not editable |
| Keys (`PressButton`) | Fully rounded, soft shadow. Shrink and darken on touch (45 ms), spring back in 150 ms |
| Click (`ClickSound`) | One click of about 5 ms, on touch only. Slider in the setup screen, 50% by default, 0 is off. Also follows the system volume, so silent mode is silent |

## Spoken commands

| Result | English | Hebrew |
| --- | --- | --- |
| New line | new line, newline, new row, enter, press enter | שורה חדשה, אנטר |
| `.` | period, full stop | נקודה |
| `,` | comma | פסיק |
| `;` | semicolon, semi colon, semi-colon | נקודה פסיק |
| `?` | question mark | סימן שאלה |
| `!` | exclamation mark, exclamation point | סימן קריאה |
| `:` | colon | נקודתיים |

- Always obeyed. Undo turns the last command back into its word. After Clear, it brings the text back.
- Saying a command twice does it twice.
- Enter adds a line. It never sends the message.
- The longest command wins, so "נקודה פסיק" is `;`, not `.,`.
- Commands split across two pieces of speech ("שורה" ... "חדשה") still work.

## Text rules

- Order: remove the model's own punctuation, find commands, tidy, then fix spacing.
- No automatic punctuation. Only what is dictated.
- Tidying is light: hesitation sounds go. Only listed small words are removed when repeated ("the the"), so real repeats stay (`WordCleaner`).
- English sentences start with a capital letter.
- Numbers stay as the model wrote them.
- Marks inside words and numbers stay: `8:30`, `3.5`, `don't`, `צה"ל`, `וכו'`.
- A line with any Hebrew is right-to-left; English only is left-to-right. A Hebrew line that starts with an English word gets an invisible direction mark (`TextDirection.ForInsert`).

## Insert

Uses the accessibility input connection (`commitText`) on a pool thread, then reads the text back to check it.

## When something fails

| Case | What happens |
| --- | --- |
| Password field | No bubble. Refused: "Not for passwords" |
| Text field changed since the start | Asks for a second tap before inserting |
| Insert not confirmed | Text stays in the box. The next Insert adds only what did not arrive (`InsertRules.Missing`). A Copy key appears |
| No text field | "Tap the text field first" |
| Clear | One tap. Undo brings the text back |
| Close with text | "Discard?": a second tap within 3 seconds, longer when the phone is set to give more time |
| Phone stops the app | The text comes back in the next box: "Your last text is back" (24 hours, `unfinished.txt` inside the app) |
| Another app has the microphone | The box says so |
| Speech recognition stops | The text stays and can still be inserted. Resume starts it again |
| Speech comes faster than it is read | "Some words were missed. Pause a moment" |
| English files missing | Switching is refused with a message |

## Threads

1. The microphone opens, reads and closes on its own thread, in 100 ms chunks.
2. Chunks go through a bounded queue of 300 (`DictationSession`).
3. One speech thread owns the model. Live speech uses 2 engine threads.
4. The screen is updated when the text changes. There is no separate update limit.
5. One cancellation token per dictation. Native memory is freed only after the native call returns.

There is no heat control. `DictationViewModel` holds all box state; the service draws `BoxState` and implements `IDictationPlatform`.
