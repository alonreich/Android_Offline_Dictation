namespace OfflineDictation.Core;

public enum SpeechLanguage { Hebrew, English }

public enum BoxAction { None, Close, Insert }

public sealed record BoxState(string Text, string Status, SpeechLanguage Language, bool Listening, BoxAction Confirming,
    bool CanInsert, bool CanUndo, bool CanClear, bool CanCopy, bool CanPause, bool CanSwitch);

public interface IDictationPlatform
{
    IStreamingRecognizer OpenModel(SpeechLanguage language);

    /// <summary>Starts recording without blocking. Disposing must not block either.</summary>
    IDisposable StartMic(Func<float[], bool> heard, Action<MicProblem> problem);

    /// <summary>Runs the action later on the screen thread.</summary>
    void Post(Action action, int delayMs = 0);

    /// <summary>Puts the text in the field without blocking, then calls back on any thread. Writes nothing once request.Stop has ended.</summary>
    void Insert(InsertRequest request, Action<InsertResult> done);

    /// <summary>Keeps the text in case the phone stops the app. Empty text removes it.</summary>
    void Keep(string text);

    /// <summary>How long a question stays. People can ask their phone for more time.</summary>
    int QuestionMs(int atLeast);

    long NowMs { get; }
}

public enum MicProblem { None, UsedByAnotherApp, Busy, Failed }

public enum InsertResult { Arrived, NotConfirmed, Empty, Password, NoField, OtherField }

/// <summary>State and commands of the dictation box. Every member is used on the screen thread only.</summary>
public sealed class DictationViewModel : IDisposable
{
    public const int QuietLimitMs = 60_000;
    public const int LongestMs = 10 * 60_000;
    public const int WarnMs = 30_000;
    public const int ConfirmMs = 3_000;
    /// <summary>A second tap this soon is a double tap, not an answer to a question the user could read.</summary>
    public const int DoubleTapMs = 500;
    public const int KeepMs = 1_500;
    /// <summary>The microphone may still hand over its last piece of 100 ms after it was stopped.</summary>
    public const int LastSoundMs = 200;

    private readonly IDictationPlatform _platform;
    private DictationSession _session;
    private IDisposable? _mic;
    private SpeechLanguage _language;
    private MicProblem _problem;
    private BoxAction _confirming;
    private readonly InsertTries _tries = new();
    private readonly CancellationTokenSource _shut = new();
    private string _text, _kept = "";
    // Translated when it is shown, so it follows a change of the phone's language.
    private Func<string>? _notice;
    private string? _app, _copied;
    private int _loading, _micNumber, _confirmNumber, _sessionNumber, _busyNumber;
    private long _lastHeardMs, _micStartedMs, _micStoppedMs = -LastSoundMs, _askedMs;
    private bool _failed, _inserting, _waitingForText, _closed, _canCopy, _warned, _keepWaiting, _listenAgain, _finishing;

    /// <summary>Before is text that was not inserted when the app was stopped. It is shown again. Cleared is text from the last box that Undo can bring back.</summary>
    public DictationViewModel(IDictationPlatform platform, SpeechLanguage language, string before = "", string cleared = "")
    {
        (_platform, _language, _text, _kept) = (platform, language, before, before);
        if (before.Length > 0) _notice = () => Words.Get("Your last text is back");
        var draft = new Draft();
        if (before.Length > 0) draft.Restore(before);
        if (cleared.Length > 0) draft.RestoreCleared(cleared);
        _session = NewSession(draft);
        StartMic();
    }

    /// <summary>Set when the box closes: text that was cleared just before, for Undo in the next box.</summary>
    public string Cleared { get; private set; } = "";

    public event Action<BoxState>? Changed;
    public event Action? Closed;
    public event Action<string>? Error;

    /// <summary>After Closed: words that were spoken but not on the screen yet. Never after a discard, a lock or Dispose.</summary>
    public event Action<string>? LateWords;

    public BoxState State => new(_text, Status(), _language, _mic != null, _confirming,
        // While it listens a short word may still be on its way. Insert waits for it.
        CanInsert: !_inserting && (_text.Length > 0 || _mic != null),
        CanUndo: !_inserting && !_failed && _session.CanUndo,
        CanClear: !_inserting && !_failed && _text.Length > 0,
        CanCopy: _canCopy && !_inserting && _text.Length > 0,
        CanPause: !_inserting,
        CanSwitch: !_inserting);

    /// <summary>What a new, empty box shows first, so that it can be drawn before the tap.</summary>
    public static BoxState Opening(SpeechLanguage language) => new("", Words.Get("Listening. Words appear in a moment…"), language, Listening: true, BoxAction.None,
        CanInsert: true, CanUndo: false, CanClear: false, CanCopy: false, CanPause: true, CanSwitch: true);

    /// <summary>False when it was not possible now, so the choice must not be remembered either.</summary>
    public bool SwitchTo(SpeechLanguage language)
    {
        if (_closed || _inserting) return false;
        if (language == _language && !_failed) return true;
        _language = language;
        _notice = null;
        if (_failed) Restart();
        else _session.Switch(Opener(language));
        Show();
        return true;
    }

    public void TogglePause()
    {
        if (_closed || _inserting) return;
        _notice = null;
        if (_failed) Restart();
        else if (_mic != null) StopListening();
        else StartMic();
        Show();
    }

    public void Pause()
    {
        if (_closed || _mic == null) return;
        StopListening();
        _notice = null;
        Show();
    }

    /// <summary>
    /// The app the user looks at now. Going to another one turns the microphone off; the text stays, and only Resume goes on.
    /// Null is a page of the phone itself that is not an app, and changes nothing.
    /// </summary>
    public void AppInFront(string? package)
    {
        if (_closed || !NeedsFront || package == null) return;
        _app ??= package;
        if (package == _app) return;
        _listenAgain = false;
        if (_mic != null) StopListening();
        _notice = () => Words.Get("Paused, you left the app. Tap Resume");
        Show();
    }

    /// <summary>The microphone is on, or will be again when an early Insert finds no words.</summary>
    public bool NeedsFront => _mic != null || _listenAgain;

    /// <summary>The box was put aside so the user could tap a field, and is back.</summary>
    public void BackFromField()
    {
        if (_closed || _inserting) return;
        _notice = null;
        Show();
    }

    /// <summary>The text is on the clipboard, so closing does not lose it.</summary>
    public void Copied() => _copied = _text;

    /// <summary>The phone was locked: microphone off and model released, text kept. It stays paused until the user resumes.</summary>
    public void Lock()
    {
        if (_closed) return;
        _listenAgain = false;
        Pause();
        // The last piece of sound would open the model again on a locked phone, so the model goes after it.
        AfterLastSound(_session.Rest);
    }

    public void Undo()
    {
        if (_closed || !State.CanUndo) return;
        ForgetNotice();
        _session.Edit(d => d.Undo());
    }

    /// <summary>One tap, because Undo brings the text back.</summary>
    public void Clear()
    {
        if (_closed || !State.CanClear) return;
        ForgetNotice();
        _session.Edit(d => d.Clear());
    }

    /// <summary>The user went on, so an old note is over. Only the warning before the longest time stays while it listens.</summary>
    private void ForgetNotice()
    {
        if (_mic != null && _warned || _notice == null) return;
        _notice = null;
        Show();
    }

    public void Close()
    {
        bool discard = _text.Length > 0 && _text != _copied;
        if (_closed || discard && !Confirmed(BoxAction.Close)) return;
        if (_text.Length == 0) Cleared = _session.LastCleared;
        // A discard is final. Otherwise words the user never saw must not be lost without a question.
        Shut(keep: false, finish: !discard && !_failed);
    }

    public void Insert()
    {
        if (_closed || !State.CanInsert || _confirming == BoxAction.Insert && TooSoon) return;
        bool allowOther = _confirming == BoxAction.Insert;
        _confirming = BoxAction.None;
        _inserting = true;
        _notice = null;
        _listenAgain = _mic != null && _text.Length == 0;
        StopMic();
        Show();
        _waitingForText = !_failed;
        if (_failed) Send(_text, allowOther);
        else AfterLastSound(() => _session.Finish(text => OnScreen(() => Send(text, allowOther))));
    }

    /// <summary>The service is ending. The text stays saved for next time. On a box that is closed already it only ends the wait for late words.</summary>
    public void Dispose()
    {
        if (!_closed) Shut(keep: true);
        if (!_finishing) return;
        _finishing = false;
        _session.Dispose();
    }

    private DictationSession NewSession(Draft draft)
    {
        int number = ++_sessionNumber;
        return new DictationSession(Opener(_language), text => OnScreen(() => { if (number == _sessionNumber) Heard(text); }),
            error => OnScreen(() => { if (number == _sessionNumber) Failed(error); }), draft: draft);
    }

    /// <summary>Speech recognition stopped: start it again behind the text that is already there.</summary>
    private void Restart()
    {
        _failed = false;
        _session.Dispose();
        var draft = _session.TakeDraft();
        _text = draft.Render();
        KeepSoon();
        _session = NewSession(draft);
        StartMic();
    }

    private void Send(string text, bool allowOther)
    {
        _waitingForText = false;
        _text = text;
        if (text.Length == 0)
        {
            Inserted(InsertResult.Empty);
            return;
        }
        Show();
        _platform.Insert(new InsertRequest(text, allowOther, _tries, _shut.Token, _session.RaisedStart), result => OnScreen(() => Inserted(result)));
    }

    private void Inserted(InsertResult result)
    {
        if (result == InsertResult.Arrived)
        {
            Shut(keep: false);
            return;
        }
        _inserting = false;
        if (_listenAgain && result == InsertResult.Empty)
        {
            // Still the same app: going to another one in between must turn the microphone off.
            string? app = _app;
            StartMic();
            _app = app;
        }
        _listenAgain = false;
        if (result == InsertResult.OtherField) Ask(BoxAction.Insert);
        else
        {
            if (result != InsertResult.Empty) _canCopy = true;
            _notice = result switch
            {
                InsertResult.Empty => () => Words.Get("Nothing to insert yet"),
                InsertResult.Password => () => Words.Get("Not for passwords"),
                InsertResult.NoField => () => Words.Get("Tap a text field, then Insert"),
                _ => () => Words.Get("Check the field. The text may be there"),
            };
        }
        Show();
    }

    private void Shut(bool keep, bool finish = false)
    {
        StopMic();
        _closed = true;
        _shut.Cancel();
        if (!keep) _platform.Keep("");
        else if (_text != _kept) _platform.Keep(_text);
        if (finish) FinishLate();
        else _session.Dispose();
        Closed?.Invoke();
    }

    /// <summary>The box is gone and the microphone is off; what was said just before still becomes text.</summary>
    private void FinishLate()
    {
        _finishing = true;
        string seen = _text;
        _platform.Post(() =>
        {
            if (!_finishing) return;
            _session.Finish(text => _platform.Post(() =>
            {
                if (!_finishing) return;
                Dispose();
                if (text.Length > 0 && text != seen) LateWords?.Invoke(text);
            }));
        }, (int)Math.Max(0, LastSoundMs - (_platform.NowMs - _micStoppedMs)));
    }

    /// <summary>Text of an older box that came late. Undo brings it back here, after everything cleared in this box itself.</summary>
    public void AddOlder(string text)
    {
        if (!_closed) _session.AddOlder(text);
    }

    private Func<IStreamingRecognizer> Opener(SpeechLanguage language)
    {
        _loading++;
        bool counted = true;
        return () =>
        {
            // After a rest the same opener runs again, and loading takes as long as the first time.
            if (!counted) OnScreen(() => { _loading++; Show(); });
            counted = false;
            var model = _platform.OpenModel(language);
            OnScreen(() => { _loading = Math.Max(0, _loading - 1); Show(); });
            return model;
        };
    }

    private void StartMic()
    {
        int number = ++_micNumber;
        _problem = MicProblem.None;
        _warned = false;
        _app = null;
        _lastHeardMs = _micStartedMs = _platform.NowMs;
        _mic = _platform.StartMic(_session.AddAudio, problem => OnScreen(() => { if (number == _micNumber) MicChanged(problem); }));
        _platform.Post(() => CheckTime(number), QuietLimitMs);
    }

    private void StopMic()
    {
        _micNumber++;
        if (_mic != null) _micStoppedMs = _platform.NowMs;
        _mic?.Dispose();
        _mic = null;
    }

    /// <summary>The microphone goes off and the box stays: the model gives its last words now, not a minute later.</summary>
    private void StopListening()
    {
        StopMic();
        AfterLastSound(() => _session.Edit(_ => { }));
    }

    /// <summary>Goes on once the last piece of sound has arrived. Not when the box was closed or the microphone was used again in between.</summary>
    private void AfterLastSound(Action next)
    {
        int number = _micNumber;
        long left = LastSoundMs - (_platform.NowMs - _micStoppedMs);
        if (left <= 0) next();
        else _platform.Post(() => { if (!_closed && number == _micNumber) next(); }, (int)left);
    }

    private void MicChanged(MicProblem problem)
    {
        int busy = ++_busyNumber, mic = _micNumber;
        if (problem == MicProblem.None && _problem == MicProblem.Busy)
        {
            // The next piece of sound is only 100 ms later, too soon to have read that words were missed.
            _platform.Post(() =>
            {
                if (_closed || busy != _busyNumber || mic != _micNumber) return;
                _problem = MicProblem.None;
                Show();
            }, _platform.QuestionMs(ConfirmMs));
            return;
        }
        _problem = problem;
        if (problem == MicProblem.Failed)
        {
            StopListening();
            _notice = () => Words.Get("Microphone stopped. Tap Resume");
        }
        Show();
    }

    private void CheckTime(int number)
    {
        if (_closed || number != _micNumber) return;
        // A television could keep it listening for ever, so there is also a limit on the whole time.
        long quiet = QuietLimitMs - (_platform.NowMs - _lastHeardMs), whole = LongestMs - (_platform.NowMs - _micStartedMs);
        if (quiet <= 0 || whole <= 0)
        {
            StopListening();
            _notice = () => Words.Get(whole <= 0 ? "Paused after 10 minutes. Tap Resume" : "Paused, no speech. Tap Resume");
            Show();
            return;
        }
        if (whole <= WarnMs && !_warned)
        {
            _warned = true;
            _notice = () => Words.Get("Stops in 30 seconds");
            Show();
        }
        _platform.Post(() => CheckTime(number), (int)Math.Min(quiet, whole > WarnMs ? whole - WarnMs : whole) + 100);
    }

    private void Heard(string text)
    {
        if (_text != text)
        {
            _lastHeardMs = _platform.NowMs;
            // The warning stays until the pause; other notes are over once there is new text.
            // With the microphone off these are only the last words, and the note says why it is off.
            if (!_warned && _mic != null) _notice = null;
        }
        _text = text;
        KeepSoon();
        Show();
    }

    private void KeepSoon()
    {
        if (_keepWaiting || _text == _kept) return;
        _keepWaiting = true;
        _platform.Post(() =>
        {
            _keepWaiting = false;
            if (_closed || _text == _kept) return;
            _platform.Keep(_kept = _text);
        }, KeepMs);
    }

    private void Failed(Exception error)
    {
        _failed = true;
        _listenAgain = false;
        _loading = 0;
        _notice = null;
        StopMic();
        Error?.Invoke(error.GetType().Name);
        if (_waitingForText) _inserting = _waitingForText = false;
        Show();
    }

    private bool TooSoon => _platform.NowMs - _askedMs < DoubleTapMs;

    private bool Confirmed(BoxAction action)
    {
        if (_confirming == action)
        {
            if (TooSoon) return false;
            _confirming = BoxAction.None;
            return true;
        }
        Ask(action);
        Show();
        return false;
    }

    private void Ask(BoxAction action)
    {
        int number = ++_confirmNumber;
        _confirming = action;
        _askedMs = _platform.NowMs;
        _platform.Post(() =>
        {
            if (_closed || number != _confirmNumber || _confirming == BoxAction.None) return;
            _confirming = BoxAction.None;
            Show();
        }, _platform.QuestionMs(ConfirmMs));
    }

    private string Status()
    {
        if (_confirming == BoxAction.Close) return Words.Get("This deletes the text");
        if (_inserting) return Words.Get("Inserting…");
        if (_confirming == BoxAction.Insert) return Words.Get("This is a different text field");
        if (_notice != null) return _notice();
        if (_failed) return Words.Get("Speech stopped. Tap Resume");
        if (_mic == null) return Words.Get("Paused");
        if (_problem == MicProblem.UsedByAnotherApp) return Words.Get("Another app is using the microphone");
        if (_problem == MicProblem.Busy) return Words.Get("Some words were missed. Pause a moment");
        return Words.Get(_loading > 0 ? "Listening. Words appear in a moment…" : "Listening");
    }

    private void OnScreen(Action action) => _platform.Post(() => { if (!_closed) action(); });

    private void Show() => Changed?.Invoke(State);
}
