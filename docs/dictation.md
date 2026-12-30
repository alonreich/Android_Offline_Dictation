# Dictation

## Box and keys

| Topic | Rule |
| --- | --- |
| Bubble | Just above the text row. Can be dragged, or put left or right in the setup screen (`BubbleSide`), and stays there. While a finger drags it, window changes do not move it. With a real keyboard (Bluetooth or USB) it also shows in a text field without the phone's own keyboard. Not shown on password fields |
| Box | 86% of the width, 60% of the height (80% with big text), centred. Stays until Insert or Close. Two rows of 48 dp keys below the text; one row when the phone is on its side. A thin edge (`Look.Edge`) separates it from the app behind. Drawn again, with its text, when the text size, display size, language, dark mode or rotation changes (`Appearance`), and goes back to the line that was being read (`FirstInSight`) |
| Opening | The next box is built, and added hidden, while the bubble waits, and already drawn as it will look right after the tap (`DictationViewModel.Opening`). A tap only shows it. The hidden box never keeps the screen on, and no microphone or model is opened early. Windows are removed after the tap, not during it |
| Last words | When the microphone stops, the model gives its last words after 0.2 s, not when it is let go a minute later. Insert waits for them too, and a lock lets go of the model only after them, or the late sound would load it again (`AfterLastSound`) |
| Microphone sign | Green microphone while listening, crossed grey one when paused, always with the word |
| Reading back | New words scroll the text only when it is already at the end |
| Close | Grey. Red only while it asks "Discard?" |
| Questions | The status words turn to the warning colour (`Look.Warn`) while the box asks something |
| Language | HE / EN switch in the dictation box, always visible, different colours. Switching adds a space. Off while inserting |
| Copy | Shows "Text Copied" in the middle of the box for 3 s, then fades (`SayInTheMiddle`) |
| Typos | Fixed in WhatsApp after Insert. The box is not editable |
| Keys (`PressButton`) | Fully rounded, soft shadow. Shrink and darken on touch (45 ms), spring back in 150 ms. Keys in one row have the same height. A key asks for a new layout whenever its words change, or Android keeps its old height and cuts Hebrew |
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

- Always obeyed. Undo turns the last command back into its word. After Clear, it brings the text back; after several Clears, one text at a time, newest first. Undo keeps working after speech recognition stopped and was resumed.
- Saying a command twice does it twice.
- Enter adds a line. It never sends the message.
- The longest command wins, so "נקודה פסיק" is `;`, not `.,`.
- A line break at the end of the text shows as a small ↵ in the box, because nothing else would change (`LineSign`). It is only drawn: it is never inserted or copied.
- The English model hears a lone "comma" or "question mark" as punctuation of its own, which is removed. So in English dictation a short sound that stands alone and left no word is read once more by itself, and counts only when it is exactly a spoken command (`CarefulSpeech`). Not in voice notes. Said with no pause at all, a mark can still be misheard.
- Commands split across two pieces of speech ("שורה" ... "חדשה") still work.

## Text rules

- Order: remove the model's own punctuation, find commands, tidy, then fix spacing.
- No automatic punctuation. Only what is dictated.
- Tidying is light: hesitation sounds go. Only listed small words are removed when repeated ("the the"), so real repeats stay (`WordCleaner`).
- English sentences start with a capital letter. The model writes every piece of speech as a sentence of its own, so common first words lose that capital again unless a period or new line was spoken (`WordCleaner.SentenceStarters`). Words that can be names keep it, such as Will, Mark and May.
- Behind an unfinished sentence in the field, the first letter becomes small on Insert, but only when the app itself raised it (`RaisedStart`). Names keep their capital.
- A piece of speech ends only when it is really quiet for 0.7 s (`SoundWatch`), or after waiting 4 s in a noisy place. The engine alone would end it while the next word was being said, and lose that word. This holds for voice notes too.
- Numbers stay as the model wrote them.
- Marks inside words and numbers stay: `8:30`, `3.5`, `don't`, `צה"ל`, `וכו'`.
- A line with any Hebrew is right-to-left; English only is left-to-right. A Hebrew line that starts with an English word gets an invisible direction mark (`TextDirection.ForInsert`).

## Insert

Uses the accessibility input connection (`commitText`) on a pool thread, then reads the text on both sides of the cursor to check it (`InsertRules.Arrived`): what matters is that the text is there once more than before, not where the cursor is. A space is added before and after when a word touches the text, but not behind an opening bracket or a dash that joins a letter ("ב-"). Direction marks are not counted as text. The check also ignores spaces and line breaks, because some fields drop, double or replace them. A line break alone can be inserted; it must stand right behind what was before the cursor.

`InsertWriter` does the writing and is unit tested with made-up fields. `InsertTries` remembers, for each field, what was tried without proof. Only the same field may say "it is already there"; a field the phone cannot number is always written. So a retry never loses the draft to another field that has the same words. Tries are compared without direction marks, because one more Hebrew word can add a mark in front of an English start. The rest of a line that is already in the field gets no mark of its own, so such a line keeps the direction the other app gives it.

Every Insert carries a stop sign that ends with its box, looked at until the moment of writing. A late answer never reaches a box opened later.

A field is known by its app, its id and a number the other app gives its view, because two chats can share an id.

## When something fails

| Case | What happens |
| --- | --- |
| Password field | No bubble. Refused: "Not for passwords" |
| Text field changed since the start | Asks for a second tap before inserting |
| Insert before the words show | Insert is on while the microphone is on. It waits for the last words. If there are none it says "Nothing to insert yet" and listens again, but not after a lock or in another app |
| Another app comes to the front | Listening pauses, the box says why, and the text stays. Only Resume goes on |
| Insert not confirmed | Text stays in the box. The next Insert in that field adds only what did not arrive, however many tries it takes (`InsertTries`). A Copy key appears |
| No text field | The box folds away: "Tap a text field, then the blue bubble." The bubble brings it back, and Insert does not ask again. Until then a T icon or a share says "Finish your text first. Tap the blue bubble" |
| Clear | One tap. Undo brings the text back, also in the next box when this one was closed right after Clear: from memory only, for 10 minutes, and not after a lock (`ClearedText`) |
| Close during Insert | Asks "Discard?". Nothing is written any more, unless the text was already on its way |
| Close before the words show | The box closes at once. What was still coming is brought back by Undo in the next box, also when that one is open already (`ClearedText.Follow`): behind what was cleared there, from memory only, for 10 minutes. Not after "Discard?", a lock, or when a newer box closed first |
| Close with text | Closes at once when the text was copied and has not changed. Otherwise "Discard?": a second tap within 3 seconds, longer when the phone is set to give more time. A tap in the first half second is a double tap and does not count, also for "Insert here?" |
| Phone stops the app | The text comes back in the next box: "Your last text is back" (24 hours, `unfinished.txt` inside the app). A save that fails leaves the older text (`KeptText`) |
| Another app has the microphone | The box says so |
| Speech recognition stops | The text stays and can still be inserted. Resume starts it again |
| Speech comes faster than it is read | "Some words were missed. Pause a moment", for at least 3 seconds |
| English files missing | Switching is refused with a message |

## Threads

1. The microphone opens, reads and closes on its own thread, in 100 ms chunks.
2. Chunks go through a bounded queue of 300 (`DictationSession`).
3. One speech thread owns the model. Live speech uses 2 engine threads.
4. The screen is updated when the text changes. There is no separate update limit.
5. One cancellation token per dictation. Native memory is freed only after the native call returns.

There is no heat control. `DictationViewModel` holds all box state; the service draws `BoxState` and implements `IDictationPlatform`.
