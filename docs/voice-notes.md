# Voice notes

Two ways in: WhatsApp > Share > this app, or the small **T** icon beside a voice note. Share does not depend on WhatsApp's screen, so it still works if a WhatsApp update breaks the icons.

## Reading a recording (`VoiceNoteViewModel`)

- A quick transcript comes first. The accurate one then replaces it piece by piece.
- Pieces are at most 29 s, cut at quiet moments. One or two pieces improve by themselves; longer notes show an Improve button with the time. The same key becomes Stop while it works, and Try again after a failure. English has no accurate model, so no Improve.
- Spoken commands are not obeyed: it is someone else's speech.
- Longest recording: 15 minutes.
- The phone's decoder needs about 3 ms per packet, so small Opus packets are joined up to 120 ms first (`OpusPackets`). The sound stays exactly the same: 93 s took 14.8 s before and 1.6 s now. Other formats, such as m4a, are not joined.
- The language is detected from the first half minute. English means English, anything else means Hebrew. If the English or detector files are missing, it is always Hebrew.
- One button, "Read as English" or "Read as Hebrew", reads the same sound again in the other language. It does not translate.
- Notes of several pieces show which part is being read.
- The last note is remembered in memory, so opening it again shows its text at once. It is known by its content (`RecordingKey`), never by its address, because an app may use one address again for another sound.
- A recording shared while a box is open or the bubble is off waits in memory (`SharedRecordings`), at most 10 minutes, and opens by itself. After that the app says to share it again. Only the newest one waits. Locking the phone drops it, with a message after unlocking.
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

- Known day: match that day's save time (-1 to +5 min) and length (1 s). If none fits, use the day in the file name (`PTT-yyyyMMdd`) with the exact length, for notes downloaded late.
- No visible day: search all weeks by time and length.
- One match opens, with its date shown in the box. Several ask "Which day?", three at a time with a Back key, on a card low on the screen so the date in the chat stays visible. None shows a message. A day that has two recordings in the whole list shows their time too, and seconds when the minute is the same (`DayLabel`).
- A card stays above the phone's own buttons (`CardPlace`, `KeepCardClear`) and is drawn again when text size, language, colours or rotation change. Its keys stack with big text, also on a phone on its side.
- Times are read without hidden direction marks, and short Hebrew months ("דצמ׳") are known. A date written only with numbers is never guessed.
- Never guess between several recordings: many share the same time and length on different days.
- "Wrong note?" lists the other recordings that fit. The open note stays until another is chosen.
- Do not sort week folders by name. WhatsApp can name the last week of December "week 01" of the old year. Use the last change.
- Search six folders at once, and list a folder again only when it changed. The list is kept in memory only. Searching 60 folders takes about 3 s the first time and 0.5 s after.

Log lines (counts only): `watching WhatsApp`, `notes on screen`, `note tapped`, `recordings that fit`.
