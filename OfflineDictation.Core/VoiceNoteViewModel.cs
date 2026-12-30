namespace OfflineDictation.Core;

public sealed record VoiceNoteState(string Text, string Status, SpeechLanguage? Language, bool CanImprove, bool CanStop, bool CanRetry, bool Busy, bool Complete);

public sealed class RecordingTooLongException : Exception;

public interface IAccurateModel : IDisposable
{
    string Transcribe(float[] samples, CancellationToken stop);
}

public interface IVoiceNotePlatform
{
    /// <summary>Tells the language from the first half minute.</summary>
    SpeechLanguage DetectLanguage(float[] samples);

    IStreamingRecognizer OpenModel(SpeechLanguage language);
    bool HasAccurateModel(SpeechLanguage language);
    IAccurateModel OpenAccurateModel(CancellationToken stop);
    void Post(Action action);
}

/// <summary>Turns the recording into 16 kHz sound. Percent reports how far it is, when that is known. Ends with an OperationCanceledException soon after stop.</summary>
public delegate float[] DecodeSound(Action<int> percent, CancellationToken stop);

/// <summary>What was already read from one recording, so going back to it costs nothing. Kept in memory only.</summary>
public sealed class NoteMemory
{
    internal sealed record Reading(string[] Texts, int Improved, bool Better);

    internal Dictionary<SpeechLanguage, Reading> Readings { get; } = [];
    internal SpeechLanguage? Last { get; set; }
}

/// <summary>Shows a quick transcript first, then replaces it piece by piece with the accurate one.</summary>
public sealed class VoiceNoteViewModel : IDisposable
{
    public const int AutomaticPieces = 2;
    public const int SecondsPerPiece = 30;

    private readonly IVoiceNotePlatform _platform;
    private readonly DecodeSound _decode;
    private readonly NoteMemory _memory;
    private readonly Lock _soundLock = new();
    private (float[] Samples, List<Range> Pieces)? _sound;
    private CancellationTokenSource _stop = new();
    private string[] _texts = [];
    // Translated when it is shown, so it follows a change of the phone's language.
    private Func<string> _status = () => "";
    private SpeechLanguage? _language;
    private int _improved;
    private bool _canImprove, _canRetry, _closed, _busy, _quickDone, _better, _interrupted;

    public VoiceNoteViewModel(IVoiceNotePlatform platform, Func<float[]> decode, NoteMemory? memory = null) : this(platform, (_, _) => decode(), memory) { }

    public VoiceNoteViewModel(IVoiceNotePlatform platform, DecodeSound decode, NoteMemory? memory = null)
    {
        (_platform, _decode, _memory) = (platform, decode, memory ?? new NoteMemory());
        _language = _memory.Last;
        if (!Recall()) Start();
    }

    public event Action<VoiceNoteState>? Changed;
    public event Action<string>? Error;

    /// <summary>Complete is true once the whole recording was read, also when it can still be improved.</summary>
    public VoiceNoteState State => new(string.Join(' ', _texts.Where(t => t.Length > 0)), _status(), _language, _canImprove, _busy && _quickDone && _better, _canRetry, _busy, _quickDone);

    public void SwitchTo(SpeechLanguage language)
    {
        if (_closed || language == _language) return;
        _stop.Cancel();
        _language = language;
        if (!Recall()) Start();
    }

    public void Improve()
    {
        if (_closed || !_canImprove || _language is not { } language) return;
        ImproveFrom(language, _improved);
    }

    /// <summary>Ends the slow work. The text so far stays, and Improve continues from here.</summary>
    public void StopImproving()
    {
        if (_closed || !State.CanStop) return;
        _stop.Cancel();
        _busy = false;
        _canImprove = true;
        Show(() => Words.Get("Stopped"));
    }

    public void Retry()
    {
        if (_closed || !_canRetry) return;
        if (_quickDone && _language is { } language) ImproveFrom(language, _improved);
        else Start();
    }

    /// <summary>The phone was locked: stop working at once.</summary>
    public void Lock()
    {
        if (_closed || !_busy) return;
        _interrupted = true;
        _busy = false;
        _stop.Cancel();
        Show(() => Words.Get("Stopped while the phone was locked"));
    }

    /// <summary>Continues where Lock stopped.</summary>
    public void Unlock()
    {
        if (_closed || !_interrupted) return;
        _interrupted = false;
        if (!_quickDone || _language is not { } language) Start();
        else ImproveFrom(language, _improved);
    }

    public void Dispose()
    {
        _closed = true;
        _stop.Cancel();
    }

    private void ImproveFrom(SpeechLanguage language, int piece)
    {
        _stop = new CancellationTokenSource();
        _canImprove = _canRetry = false;
        _busy = true;
        Show(() => Words.Get("Improving…"));
        Run((_, stop) => Improve(language, piece, stop));
    }

    private bool Recall()
    {
        if (_language is not { } language || !_memory.Readings.TryGetValue(language, out var known)) return false;
        _stop = new CancellationTokenSource();
        _memory.Last = language;
        (_texts, _improved, _better, _quickDone) = ([.. known.Texts], known.Improved, known.Better, true);
        _busy = _canRetry = _interrupted = false;
        _canImprove = known.Better && known.Improved < known.Texts.Length;
        Show(_canImprove && _improved == 0 ? QuickOnly(_texts.Length) : Finished());
        return true;
    }

    private void Remember()
    {
        if (_language is not { } language) return;
        _memory.Last = language;
        _memory.Readings[language] = new([.. _texts], _improved, _better);
    }

    private void Start()
    {
        _stop.Cancel();
        _stop = new CancellationTokenSource();
        _texts = [];
        _canImprove = _canRetry = _quickDone = _interrupted = _better = false;
        _improved = 0;
        _busy = true;
        Show(() => Words.Get("Transcribing…"));
        Run(ReadQuickly);
    }

    private void Run(Action<SpeechLanguage?, CancellationToken> work)
    {
        var (language, stop) = (_language, _stop.Token);
        new Thread(() =>
        {
            try { work(language, stop); }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                OnScreen(stop, () =>
                {
                    _busy = false;
                    _canRetry = ex is not RecordingTooLongException;
                    Error?.Invoke(ex.GetType().Name);
                    bool nothing = _texts.All(t => t.Length == 0), whole = _quickDone;
                    if (ex is RecordingTooLongException) Show(() => Words.Get("Too long. The limit is 15 minutes"));
                    else if (nothing) Show(() => Words.Get("This recording could not be read"));
                    else Show(() => Words.Get(whole ? "Could not improve. The quick text is complete" : "Stopped early. Some text may be missing"));
                });
            }
        }) { IsBackground = true, Name = "voice note" }.Start();
    }

    private (float[] Samples, List<Range> Pieces) Sound(CancellationToken stop)
    {
        // Not a Lazy: that would remember a failure, and then Try again could never work.
        lock (_soundLock)
        {
            if (_sound is { } known) return known;
            // Another run may have held this while its decoder came to a stop.
            stop.ThrowIfCancellationRequested();
            float[] samples = _decode(percent => OnScreen(stop, () => Show(() => Words.Get("Opening… {0}%", percent))), stop);
            // What a stopped decoder gives back is not the whole recording.
            stop.ThrowIfCancellationRequested();
            var sound = (samples, AudioTools.Split(samples));
            _sound = sound;
            return sound;
        }
    }

    private void ReadQuickly(SpeechLanguage? chosen, CancellationToken stop)
    {
        var (samples, pieces) = Sound(stop);
        OnScreen(stop, () => Show(() => Words.Get("Transcribing…")));
        var language = chosen ?? (pieces.Count == 0 ? SpeechLanguage.Hebrew : _platform.DetectLanguage(samples[pieces[0]]));
        stop.ThrowIfCancellationRequested();
        OnScreen(stop, () =>
        {
            _language = language;
            Show(_status);
        });
        OnScreen(stop, () => _texts = [.. pieces.Select(_ => "")]);
        using (var model = _platform.OpenModel(language))
        {
            for (int i = 0; i < pieces.Count; i++)
            {
                int number = i + 1;
                if (pieces.Count > 1) OnScreen(stop, () => Show(() => Words.Get("Transcribing part {0} of {1}…", number, pieces.Count)));
                string done = "";
                var (start, length) = pieces[i].GetOffsetAndLength(samples.Length);
                for (int at = 0; at < length; at += AudioTools.Rate)
                {
                    stop.ThrowIfCancellationRequested();
                    model.Accept(samples.AsSpan(start + at, Math.Min(AudioTools.Rate, length - at)).ToArray());
                    string now = Join(done, model.Text);
                    if (model.IsEndpoint)
                    {
                        done = now;
                        model.Reset();
                    }
                    Put(i, now, stop);
                }
                Put(i, Join(done, model.Finish()), stop);
            }
        }
        bool better = _platform.HasAccurateModel(language) && pieces.Count > 0;
        bool goOn = better && pieces.Count <= AutomaticPieces;
        OnScreen(stop, () =>
        {
            _quickDone = true;
            _better = better;
            Remember();
            if (goOn) return;
            _busy = false;
            _canImprove = better;
            Show(better ? QuickOnly(pieces.Count) : Finished());
        });
        if (goOn) Improve(language, 0, stop);
    }

    private void Improve(SpeechLanguage language, int from, CancellationToken stop)
    {
        var (samples, pieces) = Sound(stop);
        OnScreen(stop, () => Show(() => Words.Get("Improving…")));
        using var model = _platform.OpenAccurateModel(stop);
        for (int i = from; i < pieces.Count; i++)
        {
            int number = i + 1;
            if (pieces.Count > 1) OnScreen(stop, () => Show(() => Words.Get("Improving part {0} of {1}…", number, pieces.Count)));
            string text = model.Transcribe(samples[pieces[i]], stop).Trim();
            stop.ThrowIfCancellationRequested();
            if (text.Length > 0) Put(i, text, stop);
            OnScreen(stop, () =>
            {
                _improved = number;
                Remember();
            });
        }
        OnScreen(stop, () =>
        {
            _busy = false;
            Show(Finished());
        });
    }

    private static Func<string> QuickOnly(int pieces) => () => Words.Get("Quick version. Improve takes about {0} min", Math.Max(1, pieces * SecondsPerPiece / 60));

    private Func<string> Finished()
    {
        bool nothing = _texts.All(t => t.Length == 0), stopped = _canImprove;
        return () => Words.Get(nothing ? "No speech found" : stopped ? "Stopped" : "Done");
    }

    private static string Join(string a, string b) => (a + " " + b.Trim()).Trim();

    private void Put(int piece, string text, CancellationToken stop) => OnScreen(stop, () =>
    {
        if (_texts[piece] == text) return;
        _texts[piece] = text;
        Show(_status);
    });

    private void OnScreen(CancellationToken stop, Action action) => _platform.Post(() =>
    {
        if (!_closed && !stop.IsCancellationRequested) action();
    });

    private void Show(Func<string> status)
    {
        _status = status;
        Changed?.Invoke(State);
    }
}
