using Action = System.Action;
using Android.AccessibilityServices;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Views.Accessibility;
using Android.Widget;
using OfflineDictation.Core;

namespace OfflineDictation.Droid;

public sealed partial class DictationService : IVoiceNotePlatform
{
    private const int LookDelayMs = 200, ChangeDelayMs = 700, StillMs = 60_000, MarkSize = 48, MarkInset = 7, ContinueMs = 10_000;

    private enum Watching { Nothing, Moves, Everything }

    private readonly List<PressButton> _marks = [];
    private readonly List<Rect> _places = [];
    private readonly NoteDays<Rect> _days = new();
    private VoiceNoteViewModel? _note;
    private Watching _watching;
    private long _movedMs;
    private int _searchRun;
    private bool _lookWaiting, _looking, _lookAgain, _searching, _opening;
    // The last recording read, so opening it again costs nothing. Memory only, and forgotten when the phone locks.
    private (string Key, NoteMemory Memory)? _lastNote;
    private readonly LastMiss _missed = new();
    private Rect? _asked;
    private long _allowedMs = -ContinueMs;

    internal static DictationService? Current { get; private set; }

    /// <summary>
    /// Scrolling hides the icons at once; they come back in the right place when the screen is still.
    /// After a minute without movement only scrolling and window changes wake this up, so an open but idle chat costs nothing.
    /// </summary>
    private void NotesEvent(EventTypes type)
    {
        if (_locked) return;
        if (type == EventTypes.ViewScrolled)
        {
            HideMarks();
            // While a box covers the notes nothing is read, so a scroll there makes the days unsure.
            if (NotesCovered) _days.Forget();
            _handler?.RemoveCallbacks(FindNotes);
            _lookWaiting = false;
            Moved();
        }
        else if (SystemClock.ElapsedRealtime() - _movedMs > StillMs) Watch(Watching.Moves);
        else LookSoon(ChangeDelayMs);
    }

    private void Moved()
    {
        _movedMs = SystemClock.ElapsedRealtime();
        LookSoon(LookDelayMs);
    }

    private void LookSoon(int delayMs)
    {
        if (_lookWaiting) return;
        _lookWaiting = true;
        _handler?.PostDelayed(FindNotes, delayMs);
    }

    /// <summary>A box or card of ours is over the notes. A box that was put aside is not.</summary>
    private bool NotesCovered => _box != null && !_folded || _card != null || _opening;

    private void FindNotes()
    {
        _lookWaiting = false;
        if (_locked) return;
        if (_looking)
        {
            _lookAgain = true;
            return;
        }
        _looking = true;
        _ = Task.Run(() =>
        {
            List<Rect>? places = null;
            List<DateOnly?> days = [];
            try
            {
#if TEST_AUDIO
                // Test builds put one icon on the Settings search page, so no private chat is needed to check it.
                if (WhatsAppNotes.IconsOn(this) && RootInActiveWindow?.PackageName == "com.android.settings.intelligence") places = [new Rect(100, 900, 300, 1000)];
#endif
                if (WhatsAppNotes.IconsOn(this) && RootInActiveWindow is { } root && root.PackageName == WhatsAppNotes.Package)
                {
                    places = WhatsAppNotes.Places(root);
                    if (places.Count > 0)
                    {
                        var labels = WhatsAppNotes.DateLabels(root);
                        days = [.. places.Select(p => WhatsAppNotes.Day(labels, p))];
                    }
                }
            }
            catch (Exception ex) { Log.Warn(Tag, "look failed: " + ex.GetType().Name); }
            _handler?.Post(() =>
            {
                _looking = false;
                if (_screen == null || _locked) return;
                bool covered = NotesCovered;
                if (places == null || covered && !_days.At(places)) _days.Forget();
                Watch(places == null ? Watching.Nothing : covered ? Watching.Moves : Watching.Everything);
                if (covered) places = null;
                if (_lookAgain || _lookWaiting)
                {
                    _lookAgain = false;
                    LookSoon(LookDelayMs);
                }
                else
                {
                    if (places != null) _days.Seen(places, days);
                    ShowMarks(places ?? []);
                    ContinueAsked();
                }
            });
        });
    }

    /// <summary>Listens to more than window changes only while WhatsApp is in front, so other apps cost nothing.</summary>
    private void Watch(Watching what)
    {
        if (what == _watching || ServiceInfo is not { } info) return;
        _watching = what;
        info.EventTypes = EventTypes.WindowsChanged | what switch
        {
            Watching.Everything => EventTypes.ViewScrolled | EventTypes.WindowContentChanged,
            Watching.Moves => EventTypes.ViewScrolled,
            _ => 0,
        };
        SetServiceInfo(info);
        Log.Info(Tag, "watching WhatsApp: " + what);
    }

    private void ShowMarks(List<Rect> places)
    {
        bool same = places.Count == _places.Count && places.Zip(_places).All(x => x.First.Equals(x.Second)) && _marks.All(m => m.Visibility == ViewStates.Visible);
        if (same) return;
        if (places.Count != _places.Count) Log.Info(Tag, $"notes on screen: {places.Count}");
        _places.Clear();
        _places.AddRange(places);
        while (_marks.Count > places.Count)
        {
            View? last = _marks[^1];
            _marks.RemoveAt(_marks.Count - 1);
            Remove(ref last);
        }
        int width = _windows!.CurrentWindowMetrics.Bounds.Width(), size = Dp(MarkSize);
        for (int i = 0; i < places.Count; i++)
        {
            var p = Layout(size, size);
            p.Flags |= WindowManagerFlags.LayoutInScreen | WindowManagerFlags.LayoutNoLimits;
            p.Gravity = GravityFlags.Left | GravityFlags.Top;
            p.X = places[i].CenterX() < width / 2 ? width - size : 0;
            p.Y = places[i].CenterY() - size / 2;
            if (i < _marks.Count)
            {
                _windows.UpdateViewLayout(_marks[i], p);
                _marks[i].Text = "T";
                _marks[i].Visibility = ViewStates.Visible;
                continue;
            }
            int number = i;
            var mark = MakeButton("T", KeyStyle.Note, () => TapMark(number), raised: false, insetDp: MarkInset);
            mark.ContentDescription = Words.Get("Transcribe this voice note");
            _windows.AddView(mark, p);
            _marks.Add(mark);
        }
    }

    private void HideMarks()
    {
        foreach (var mark in _marks) mark.Visibility = ViewStates.Gone;
    }

#if TEST_AUDIO
    private int _madeUp;
#endif

    private void TapMark(int number)
    {
        if (_searching || number >= _places.Count) return;
        if (_folded)
        {
            Say(Words.Get("Finish your text first. Tap the blue bubble"));
            return;
        }
#if TEST_AUDIO
        // Made-up days, so the question can be checked without real recordings. The third and fourth are of one day, on two pages.
        // Every second tap shows two of one day, so that it asks for the time. The second of the long list was sent earlier than it was saved.
        var made = (_madeUp++ % 2 == 0 ? new[] { 0, 1, 4, 4.0007, 16, 25, 36 } : [0, 0.0007]).Select((ago, i) => new WhatsAppNotes.SavedNote(Android.Net.Uri.Parse($"file:///sdcard/Android/data/com.offlinedictation.app/files/share-{(i % 2 == 0 ? "he" : "en")}.ogg")!, DateTime.Now.AddDays(-ago),
            i == 1 && _madeUp % 2 == 1 ? DateOnly.FromDateTime(DateTime.Now.AddDays(-3)) : null)).ToList();
        // In a later turn, as after a real search.
        _handler?.Post(() => ShowDays(new ShownNote(new TimeOnly(12, 0), [12]), made, 0));
        return;
#pragma warning disable CS0162
#endif
        if (WhatsAppNotes.Folder(this) == null)
        {
            Log.Info(Tag, "note tapped: asking for the folder");
            _asked = _places[number];
            ShowAskCard();
            return;
        }
        var place = _places[number];
        var remembered = _days[number];
        _marks[number].Text = "…";
        _marks[number].ContentDescription = Words.Get("Searching");
        Search(() =>
        {
            if (RootInActiveWindow is not { } root || root.PackageName != WhatsAppNotes.Package) return null;
            int window = root.WindowId;
            _handler?.Post(() => _noteHome.Start(window, WhatsAppNotes.Package));
            var note = WhatsAppNotes.Read(root, place, out string report);
            var labels = WhatsAppNotes.DateLabels(root);
            var day = WhatsAppNotes.Day(labels, place) ?? remembered;
            if (note != null) note = day != null ? note with { Day = day } : WhatsAppNotes.Around(root, labels, place, note);
            Log.Info(Tag, $"note tapped: {report} day={day != null} labels={labels.Count} read={labels.Count(l => l.Day != null)}");
            return note;
        }, choose: false);
    }

    /// <summary>Opens the recording when exactly one fits. When several fit it asks for the day instead of guessing.</summary>
    private void Search(Func<ShownNote?> read, bool choose, WhatsAppNotes.SavedNote? except = null)
    {
        if (_searching) return;
        _searching = true;
        _opening = false;
        int run = ++_searchRun;
        _ = Task.Run(() => SearchNow(run, read, choose, except));
    }

    /// <summary>After a lock, a closed note, a newer recording or the end of the service, an answer that still comes is not shown any more.</summary>
    internal void ForgetSearch()
    {
        _searchRun++;
        _searching = _opening = false;
        ResetMarks();
    }

    private void ResetMarks()
    {
        foreach (var mark in _marks)
        {
            mark.Text = "T";
            mark.ContentDescription = Words.Get("Transcribe this voice note");
        }
    }

    private void SearchNow(int run, Func<ShownNote?> read, bool choose, WhatsAppNotes.SavedNote? except)
    {
        ShownNote? note = null;
        List<WhatsAppNotes.SavedNote> fits = [];
        bool searched = false, sure = false;
        try
        {
            string report = "";
            note = read();
            if (note != null && WhatsAppNotes.Folder(this) is { } folder)
            {
                (fits, sure) = WhatsAppNotes.FindFiles(this, folder, note, everywhere: choose, out report);
                searched = true;
            }
            Log.Info(Tag, "recordings that fit: " + report);
            fits.RemoveAll(f => f.Uri.Equals(except?.Uri));
        }
        catch (Exception ex) { Log.Error(Tag, "note failed: " + ex.GetType().Name); }
        _handler?.Post(() =>
        {
            if (run != _searchRun) return;
            _searching = false;
            ResetMarks();
            if (_locked) return;
            if (note == null || !searched) Say(Words.Get("Could not find it. Hold the note, tap Share, then Transcribe"));
            else if (fits.Count == 0) Say(Words.Get(except != null ? "No other one fits"
                // Playing it did not help, so do not ask for it again.
                : _missed.Again(note) ? "Could not find it. Hold the note, tap Share, then Transcribe" : "Play it once in WhatsApp, then tap T"));
            else if (fits.Count == 1 && sure && !choose) OpenSaved(fits[0], note);
            else ShowDays(note, fits, 0);
        });
    }

    /// <summary>The phone's file service can answer slowly, so the file is opened off the screen thread, and the tap only hides the card.</summary>
    private void OpenSaved(WhatsAppNotes.SavedNote saved, ShownNote note)
    {
        ForgetSearch();
        int run = _searchRun;
        _opening = true;
        _ = Task.Run(() =>
        {
            ParcelFileDescriptor? file = null;
            long size = 0;
            try
            {
                file = ContentResolver!.OpenFileDescriptor(saved.Uri, "r");
                size = file?.StatSize ?? 0;
            }
            catch (Exception ex) { Log.Error(Tag, "note failed: " + ex.GetType().Name); }
            if (_handler?.Post(() => Opened(run, file, size, saved, note)) != true) CloseFile(file);
        });
    }

    private void Opened(int run, ParcelFileDescriptor? file, long size, WhatsAppNotes.SavedNote saved, ShownNote note)
    {
        // A lock, a share or another tap came in between.
        if (run != _searchRun)
        {
            CloseFile(file);
            return;
        }
        _opening = false;
        if (file == null)
        {
            Say(Words.Get("This recording could not be opened"));
            UpdateBubble();
            return;
        }
        Waiting.Arrived(Waiting.Begin(), new Recording(file, () => DayName(saved, saved.CameLate() ? DayDetail.Day : DayDetail.Time), $"{saved.Uri} {saved.At.Ticks} {size}",
            service => service.Search(() => note, choose: true, except: saved)), SystemClock.ElapsedRealtime());
        OpenWaiting();
    }

    /// <summary>The day it was sent. The time is the saving time; for a recording that came on a later day it says so.</summary>
    private static string DayName(WhatsAppNotes.SavedNote saved, DayDetail detail) => saved.CameLate()
        ? detail == DayDetail.Day ? DayName(saved.SentDay().ToDateTime(new TimeOnly(12, 0)), detail) : Words.Get("{0}, saved {1}", DayName(saved.SentDay().ToDateTime(new TimeOnly(12, 0)), DayDetail.Day), DayName(saved.At, detail))
        : DayName(saved.At, detail);

    private static string DayName(DateTime at, DayDetail detail)
    {
        int ago = DateOnly.FromDateTime(DateTime.Now).DayNumber - DateOnly.FromDateTime(at).DayNumber;
        // Android's own formatter knows every language; .NET's names of days may be missing on the phone.
        string Format(string pattern) => new Java.Text.SimpleDateFormat(pattern, Words.Hebrew ? Java.Util.Locale.ForLanguageTag("he") : Java.Util.Locale.English).Format(new Java.Util.Date(new DateTimeOffset(at).ToUnixTimeMilliseconds()))!;
        return (ago switch { 0 => Words.Get("Today"), 1 => Words.Get("Yesterday"), < 300 => Format("EEE d MMM"), _ => Format("d MMM yyyy") }) + (detail switch { DayDetail.Day => "", DayDetail.Time => Format(" HH:mm"), _ => Format(" HH:mm:ss") });
    }

    /// <summary>Asked when several recordings fit, or when the only one is in doubt. Three days at a time, newest first.</summary>
    private void ShowDays(ShownNote note, List<WhatsAppNotes.SavedNote> fits, int from)
    {
        if (CheckLock())
        {
            CloseCard();
            return;
        }
        Remove(ref _bubble);
        ShowMarks([]);
        // Low, so that the note and the date above it stay in sight.
        ShowCard(() => DaysCard(note, fits, from), () => Question(fits), low: true);
        CheckNoteFront();
    }

    /// <summary>The day cannot help between recordings of one day, so then it asks for the time.</summary>
    private static string Question(List<WhatsAppNotes.SavedNote> fits) => DayLabel.Between(fits) switch
    {
        Choice.Time => Words.Get("Which time?"),
        Choice.OnlyOne => Words.Get("Is it this one?"),
        _ => Words.Get("Which day?"),
    };

    private View DaysCard(ShownNote note, List<WhatsAppNotes.SavedNote> fits, int from)
    {
        const int page = 3;
        var look = Look.Of(this);
        var card = NewCard();
        card.AddView(Middle(CardText(Question(fits), 26, look.Ink, bold: true)));
        bool days = DayLabel.Between(fits) == Choice.Day;
        card.AddView(Middle(CardText(Words.Get(days ? "Look at the date above the voice note" : "Look at the time on the voice note"), 16, look.Soft, top: 6, bottom: 6)));
        foreach (var saved in fits.Skip(from).Take(page))
        {
            // The time is only useful when one day has two, on this page or another.
            string name = DayName(saved, DayLabel.For(saved, fits));
            card.AddView(CardRow(MakeButton(name, KeyStyle.Hebrew, () =>
            {
                CloseCard();
                OpenSaved(saved, note);
            }, textSize: 18, log: "day")));
        }
        bool more = from + page < fits.Count;
        var next = MakeButton(more ? Words.Get(days ? "Another day" : "More") : Words.Get("None of these"), KeyStyle.Neutral, () =>
        {
            if (more) ShowDays(note, fits, from + page);
            else
            {
                CloseCard();
                Say(Words.Get("Could not find it. Hold the note, tap Share, then Transcribe"));
            }
        });
        var cancel = MakeButton(Words.Get("Cancel"), KeyStyle.Neutral, CloseCard);
        card.AddView(from == 0 ? CardRow(next, cancel) : CardRow(MakeButton(Words.Get("Back"), KeyStyle.Neutral, () => ShowDays(note, fits, from - page)), next, cancel));
        return card;
    }

    /// <summary>The folder question is answered. If allowed, the note that was tapped opens by itself once WhatsApp is back.</summary>
    internal void FolderAnswered(bool allowed, bool wrongFolder = false)
    {
        Log.Info(Tag, "folder allowed: " + allowed);
        if (allowed) _allowedMs = SystemClock.ElapsedRealtime();
        else
        {
            _asked = null;
            Say(Words.Get(wrongFolder ? "Wrong folder. Tap T and follow the arrow" : "Not allowed yet. Tap T to try again"));
        }
    }

    private void ContinueAsked()
    {
        if (_asked is not { } asked || _places.Count == 0 || SystemClock.ElapsedRealtime() - _allowedMs > ContinueMs) return;
        _asked = null;
        int number = _places.FindIndex(p => Math.Abs(p.CenterY() - asked.CenterY()) <= asked.Height());
        if (number >= 0) TapMark(number);
        else Say(Words.Get("Allowed. Tap T again"));
    }

    /// <summary>An opened recording. The key is the same only for the same sound. WrongNote looks for others, when there can be any.</summary>
    internal sealed record Recording(ParcelFileDescriptor File, Func<string> About, string Key, Action<DictationService>? WrongNote = null);

    /// <summary>The recording to open next. It outlives the service, so one shared while the bubble was off opens when it is on.</summary>
    internal static SharedRecordings<Recording> Waiting { get; } = new(r => CloseFile(r.File));

    internal static void CloseFile(ParcelFileDescriptor? file)
    {
        try { file?.Close(); }
        catch (Java.IO.IOException ex) { Log.Warn(Tag, "note file: " + ex.GetType().Name); }
    }

    /// <summary>Opens the waiting recording, or says that it opens when the dictation box closes.</summary>
    internal void OpenWaiting()
    {
        if (_screen == null || Current != this) return;
        if (CheckLock()) Waiting.Lock();
        else if (_dictation == null)
        {
            if (Waiting.Take(SystemClock.ElapsedRealtime()) is { } recording) OpenVoiceNote(recording);
            else if (Waiting.TakeExpired()) Say(Words.Get("It waited too long. Share the recording again"));
        }
        else if (Waiting.Waits) Say(Words.Get(_folded ? "Finish your text first. Tap the blue bubble" : "It opens when you close this box"));
    }

    private void OpenVoiceNote(Recording recording)
    {
        var (file, about, key, wrongNote) = recording;
        // The newest recording wins, also over a search that is still running.
        ForgetSearch();
        CloseCard();
        CloseNote();
        Remove(ref _bubble);
        ShowMarks([]);

        if (_lastNote?.Key != key) _lastNote = (key, new NoteMemory());
        _noteFile = file;
        (_noteAbout, _wrongNote) = (about, wrongNote);
        // Only a note that was tapped can be a wrong one. A shared one does not come with a window.
        if (wrongNote == null) _noteHome.StartAnywhere();
        // The file stays open until the box closes, so that Try again can read it.
        var note = _note = new VoiceNoteViewModel(this, (percent, stop) => SoundFile.Decode(file, percent, stop), _lastNote!.Value.Memory);
        note.Error += name => Log.Error(Tag, "voice note failed: " + name);
        DrawNote(note);
        // The user may have left the chat while the recording was looked for.
        CheckNoteFront();
    }

    private readonly NoteHome _noteHome = new(Application.Context.PackageName!);
    private int _noteFrontRun;

    /// <summary>A search, a day question that belongs to the screen, or an open transcript.</summary>
    private bool NoteInUse => _note != null || _searching || _opening || _card != null && _cardLow;

    /// <summary>The transcript belongs to its chat. Leaving that chat, also for the notifications, closes it. What was read is remembered, so T shows it again at once.</summary>
    private void CheckNoteFront()
    {
        if (!NoteInUse) return;
        int run = ++_noteFrontRun;
        _ = Task.Run(() =>
        {
            FrontWindow? front = null;
            try
            {
                if (Windows?.FirstOrDefault(w => w.IsFocused && w.Type != AccessibilityWindowType.InputMethod) is { } window)
                    front = new(window.Id, window.Type == AccessibilityWindowType.Application, window.Root?.PackageName);
            }
            catch (Exception ex) { Log.Warn(Tag, "front window not read: " + ex.GetType().Name); }
            _handler?.Post(() =>
            {
                // A locked phone keeps the note: unlocking brings it back.
                if (run != _noteFrontRun || !NoteInUse || CheckLock() || !_noteHome.Left(front, SystemClock.ElapsedRealtime())) return;
                Log.Info(Tag, $"left the chat, note closed. app={front!.IsApp}");
                ForgetSearch();
                if (_cardLow) CloseCard();
                CloseNote();
                Remove(ref _message);
            });
        });
    }

    private Func<string> _noteAbout = () => "";
    private Action<DictationService>? _wrongNote;

    private void DrawNote(VoiceNoteViewModel note)
    {
        var (about, wrongNote) = (_noteAbout, _wrongNote);
        var root = NewBox(Words.Get("Voice note"));
        var (status, text) = AddTextArea(root);
        AddExit(root, status);
        // One key for the slow work: start it, or try again after a failure. Closing the box ends it.
        var work = MakeButton(Words.Get("Improve"), KeyStyle.Neutral, () =>
        {
            if (_note is not { } open) return;
            if (open.State.CanRetry) open.Retry();
            else open.Improve();
        });
        PressButton copy = null!;
        copy = MakeButton(Words.Get("Copy"), KeyStyle.Primary, () =>
        {
            CopyText(_note?.State.Text, _note?.State.Complete != false);
            copy.ShowDone();
        });
        copy.SetCorner(GetDrawable(Resource.Drawable.ic_copy)!, GetDrawable(Resource.Drawable.ic_check)!);
        // Two plain ways out of a mistake: the other language, or another recording.
        var other = MakeButton(Words.Get("Read as English"), KeyStyle.English, () => SwitchNote(_note?.State.Language == SpeechLanguage.English ? SpeechLanguage.Hebrew : SpeechLanguage.English));
        var mistakes = wrongNote == null ? Row(other) : Row(other, MakeButton(Words.Get("Wrong note?"), KeyStyle.Neutral, () =>
        {
            // The text stays until another recording is chosen.
            Say(Words.Get("Looking for others…"));
            wrongNote(this);
        }));
        AddKeys(root, mistakes, Row(work, copy));
        AddBox(root);
        _reading = text;

        var clock = System.Diagnostics.Stopwatch.StartNew();
        string logged = "";
        VoiceNoteState? shown = null;
        note.Changed += Show;
        Show(note.State);

        void Show(VoiceNoteState now)
        {
            if (_box != root) return;
            if (shown == null || shown.Language != now.Language)
            {
                bool isEnglish = now.Language == SpeechLanguage.English;
                other.Text = Words.Get(isEnglish ? "Read as Hebrew" : "Read as English");
                other.SetStyle(isEnglish ? KeyStyle.Hebrew : KeyStyle.English);
                other.Enabled = now.Language != null;
            }
            if (shown?.Status != now.Status || shown.Language != now.Language)
                status.Text = string.Join("  •  ", new[] { about(), now.Language is { } l ? Words.Get(l.ToString()) : "", now.Status }.Where(x => x.Length > 0));
            work.Visibility = now.CanRetry || now.CanImprove ? ViewStates.Visible : ViewStates.Gone;
            work.Text = Words.Get(now.CanRetry ? "Try again" : "Improve");
            if (shown == null || shown.Text.Length > 0 != now.Text.Length > 0) copy.Enabled = now.Text.Length > 0;
            if (shown?.Busy != now.Busy) root.KeepScreenOn = now.Busy;
            if (shown?.Text != now.Text) text.Text = OfflineDictation.Core.TextDirection.ForInsert(now.Text);
            if (now.Status != logged) Log.Info(Tag, $"voice note: {logged = now.Status} at {clock.ElapsedMilliseconds} ms");
            shown = now;
        }
    }

    /// <summary>The red X beside the status: always top right, in both languages.</summary>
    private void AddExit(LinearLayout root, TextView status)
    {
        var exit = MakeButton("", KeyStyle.Exit, CloseNote, insetDp: 3, log: "close");
        exit.Icon = GetDrawable(Resource.Drawable.ic_close);
        exit.ContentDescription = Words.Get("Close");
        root.RemoveView(status);
        var top = new LinearLayout(this) { Orientation = Orientation.Horizontal, LayoutDirection = Android.Views.LayoutDirection.Ltr };
        top.SetGravity(GravityFlags.CenterVertical);
        top.AddView(status, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
        top.AddView(exit, new LinearLayout.LayoutParams(Dp(48), Dp(48)));
        root.AddView(top, 0);
    }

    private ParcelFileDescriptor? _noteFile;

    private void SwitchNote(SpeechLanguage language)
    {
        if (!LanguageReady(language)) return;
        _note?.SwitchTo(language);
    }

    private void CloseNote()
    {
        if (_note == null) return;
        _note.Dispose();
        _note = null;
        _readAt = null;
        ForgetSearch();
        CloseFile(_noteFile);
        _noteFile = null;
        RemoveSoon(ref _box);
        _handler?.Post(UpdateBubble);
    }

    IStreamingRecognizer IVoiceNotePlatform.OpenModel(SpeechLanguage language) => _models!.Open(language, commands: false);

    SpeechLanguage IVoiceNotePlatform.DetectLanguage(float[] samples) => _models!.Detect(samples);

    bool IVoiceNotePlatform.HasAccurateModel(SpeechLanguage language) => language == SpeechLanguage.Hebrew && File.Exists(AccurateModel.File(this));

    IAccurateModel IVoiceNotePlatform.OpenAccurateModel(CancellationToken stop) => new AccurateModel(AccurateModel.File(this), stop);

    void IVoiceNotePlatform.Post(Action action) => _handler!.Post(action);
}
