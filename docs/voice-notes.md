# Voice notes

Two ways in: WhatsApp > Share > this app, or the small **T** icon beside a voice note. Share does not depend on WhatsApp's screen, so it still works if a WhatsApp update breaks the icons.

## Reading a recording (`VoiceNoteViewModel`)

- A quick transcript comes first. The accurate one then replaces it piece by piece.
- Pieces are at most 29 s, cut at quiet moments. One or two pieces improve by themselves; longer notes show an Improve button with the time. While it works the status says "Ready to copy. Improving…" and there is no key; closing the box ends it. After a failure the key says Try again. English has no accurate model, so no Improve.
- Spoken commands are not obeyed: it is someone else's speech.
- Words said after a pause are kept the same way as in dictation (`CarefulSpeech`).
- Longest recording: 15 minutes.
- The phone's decoder needs about 3 ms per packet, so small Opus packets are joined up to 120 ms first (`OpusPackets`). The sound stays exactly the same: 93 s took 14.8 s before and 1.6 s now.
- Other formats, such as m4a, go to the decoder in large batches on Android 15 and newer (`BatchDecoder`): 14 minutes of m4a took 69 s before and 7.6 s now, with exactly the same sound. Phones or formats that cannot do it, or fail, use the usual way (`SoundFile.Read`). A long recording shows "Opening… 40%".
- Closing the note or locking the phone stops the decoder and the reading at once, through one stop signal per note. What a stopped decoder gave is never kept, and other notes are not touched.
- A red X closes the box: always top right. There is no Close key.
- The box belongs to its chat (`NoteHome`). Another chat, the chat list, another app or the notifications close it, and end a search or a "Which day?" that is still open. Turning or locking the phone does not. A shared recording belongs to the app that shows after the share.
- Copy shows "Text Copied" in the middle for 3 s, and the copy sign on the key becomes a check mark for 2 s and fades back in the third (`PressButton.ShowDone`).
- Copy before the whole note was read says "Copied so far" (`VoiceNoteState.Complete`).
- The language is detected from the first half minute. English means English, anything else means Hebrew. If the English or detector files are missing, it is always Hebrew.
- One button, "Read as English" or "Read as Hebrew", reads the same sound again in the other language. It does not translate.
- Notes of several pieces show which part is being read.
- The last note is remembered in memory, so opening it again shows its text at once. It is known by its content (`RecordingKey`), never by its address, because an app may use one address again for another sound. A recording that could not be read whole for this is never recognised. Until version 0.6 every streamed share was read from its end, so the text of the last one came back for the next.
- A recording shared while a box is open or the bubble is off waits in memory (`SharedRecordings`), at most 10 minutes, and opens by itself. After that the app says to share it again. Only the newest one waits. Locking the phone drops it, with a message after unlocking.
- An app may hand over a stream that can be read only once. It is kept in memory, at most 64 MB, never on the disk (`StreamedSound`). 30 s of silence from the other app ends it.
- A share that takes over half a second to open shows "Opening…". Back ends it, and it does not open later.
- The newest thing asked for wins: a share ends a search that a T icon started.
- A recording that cannot be opened is reported. While the bubble is off no message can show, so the setup screen opens.
- Copied text is marked sensitive, so Android hides it from the clipboard preview.
- Share accepts only `content:` addresses, so another app cannot point it at this app's own files.

## T icons

- Shown by default. A switch in the setup screen hides them, with or without folder access. The area that takes the tap is 48 dp.
- While WhatsApp is in front the service also listens to scroll and content events; otherwise only to window changes. After 60 s without movement it drops to scrolling and window changes.
- The day of a note is remembered while the notes stay in place, also under a box of ours (`NoteDays`). A scroll under the box or a lock forgets it.
- Scrolling hides the icons at once. They return about 0.2 s after the screen is still.
- Keep screen questions few: WhatsApp's own screen thread answers them.
- Element names come from WhatsApp 2.26.49.97: `audio_seekbar` (or `control_btn`), `date`, `conversation_row_date_divider`, `date_divider_header`. The icons, time, length and day were read correctly on a real chat.

## Folder permission

- The first tap on T shows a plain card, then the same green ring as the other guides points at USE THIS FOLDER and ALLOW ([phone.md](phone.md#the-guide-helpfix-phonepath-pointerview)). It then returns to WhatsApp and opens the tapped note.
- The guide never taps for the user, and never covers the folder's name, the question or its buttons.
- Why a folder: WhatsApp marks its voice notes with `.nomedia`, so the simple audio permission cannot read them. The only other permission opens all files on the phone. One folder is the smallest access that works.

## Finding the right recording (`VoiceNoteFinder`, `ChatDay`, `WhatsAppNotes`)

- Known day: match that day's save time (-1 to +5 min) and length (1 s). Files saved later but with that day in their name (`PTT-yyyyMMdd`) were downloaded late and are looked at together with them (`VoiceNoteFinder.Pick`).
- The exact length from the seek bar decides. When it is known and no file has it, the app asks, also about a single file. Without it, a file that was on time wins over others saved later that same day.
- While a note is paused partway, WhatsApp may show the position instead of the length. The seek bar tells which it is (`VoiceNoteFinder.Shown`).
- A file that cannot be read is skipped and counted in the log.
- No visible day: search all weeks by time and length. Then the other notes on the screen tell the day: with no date line between them they were sent on one day, so the file is the one on whose day all of them have a file (`Pick`, `OnTheirDay`). A date line below the note rules out that day and later ones. Only when this leaves none or several does it ask.
- One match opens, with its date shown in the box. Several ask "Which day?", three at a time with a Back key, on a card low on the screen so the date in the chat stays visible. Recordings of one day ask "Which time?", and a single doubtful one "Is it this one?". None says to play it once; the second time for the same note it says to use Share (`LastMiss`). A day that has two recordings in the whole list shows their time too, and seconds when the minute is the same (`DayLabel`).
- A tap on a day only hides the card. The file is opened off the screen thread and the note is drawn afterwards; another page keeps the card's window. A new window is the slow part.
- A card stays above the phone's own buttons (`CardPlace`, `KeepCardClear`) and is drawn again when text size, language, colours or rotation change. Its keys stack with big text, also on a phone on its side.
- The day shown is the day it was sent, from the file name. A recording that came later shows no time, or "saved …" when two of one day must be told apart.
- Times are read without hidden direction marks, and short Hebrew months ("דצמ׳") are known. A date written only with numbers is never guessed.
- Never guess between several recordings: many share the same time and length on different days.
- "Wrong note?" lists the other recordings that fit on any day, and those downloaded late for this day. The open note stays until another is chosen.
- Do not sort week folders by name. WhatsApp can name the last week of December "week 01" of the old year. Use the last change.
- Search six folders at once, and list a folder again only when it changed. The list is kept in memory only. Searching 60 folders takes about 3 s the first time and 0.5 s after.

WhatsApp 2.26.49.97 on the Galaxy S25 Ultra showed no date label at all (`labels=0`), and its seek bar counts in whole seconds, so there the notes around the tapped one decide. In the log of real chats all 7 taps after the change found one sure file; all 6 before it had to ask.

`bar=` tells what the seek bar counts in, `labels=` how many date labels were found and `read=` how many could be read.

Log lines (counts only): `watching WhatsApp`, `notes on screen`, `note tapped`, `recordings that fit`.
