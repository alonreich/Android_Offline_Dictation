using System.Threading.Channels;

namespace OfflineDictation.Core;

public interface IStreamingRecognizer : IDisposable
{
    void Accept(float[] samples);
    string Text { get; }
    bool IsEndpoint { get; }
    void Reset();
    string Finish();
}

public sealed class DictationSession : IDisposable
{
    public const int QueueSize = 300;

    private readonly record struct Work(float[]? Audio, Action<Draft>? Edit = null, Func<IStreamingRecognizer>? Open = null, bool Rest = false, bool Aside = false);

    private readonly Channel<Work> _queue = Channel.CreateBounded<Work>(new BoundedChannelOptions(QueueSize) { SingleReader = true });
    private readonly CancellationTokenSource _stop = new();
    private readonly Draft _draft;
    private readonly TimeSpan _idle;
    private Func<IStreamingRecognizer> _open;
    private readonly Action<string> _changed;
    private readonly Action<Exception> _failed;
    private readonly Thread _thread;
    private int _disposed;
    private volatile bool _canUndo;
    private volatile string _lastCleared;
    private volatile bool _raisedStart;

    public DictationSession(Func<IStreamingRecognizer> open, Action<string> changed, Action<Exception> failed, TimeSpan? idle = null, Draft? draft = null)
    {
        _draft = draft ?? new Draft();
        (_canUndo, _lastCleared) = (_draft.CanUndo, _draft.LastCleared);
        _idle = idle ?? TimeSpan.FromMinutes(1);
        (_open, _changed, _failed) = (open, changed, failed);
        _thread = new Thread(Run) { IsBackground = true, Name = "speech" };
        _thread.Start();
    }

    public bool CanUndo => _canUndo;

    /// <summary>The text that Undo would bring back after Clear.</summary>
    public string LastCleared => _lastCleared;

    /// <summary>Whether the newest text starts with a capital that only the start of the text gave it.</summary>
    public bool RaisedStart => _raisedStart;

    /// <summary>After a failure: the text with everything Undo knows, for the next session. This one no longer touches it.</summary>
    public Draft TakeDraft()
    {
        _draft.CommitPartial();
        return _draft;
    }

    public bool AddAudio(float[] samples) => _queue.Writer.TryWrite(new Work(samples));

    public void Edit(Action<Draft> edit) => _ = WriteAsync(new Work(null, edit));

    /// <summary>Text for Undo from an older box. It does not end the words that are being said.</summary>
    public void AddOlder(string text) => _ = WriteAsync(new Work(null, d => d.AddOlder(text), Aside: true));

    /// <summary>Speech heard before this call goes to the old model, speech after it to the new one.</summary>
    public void Switch(Func<IStreamingRecognizer> open) => _ = WriteAsync(new Work(null, null, open));

    /// <summary>Lets go of the model now. The text stays, and the next sound opens the model again.</summary>
    public void Rest() => _ = WriteAsync(new Work(null, null, null, true));

    public void Finish(Action<string> done) => Edit(draft =>
    {
        string text = draft.Render();
        _raisedStart = draft.RaisedStart;
        done(text);
    });

    public bool WaitForExit(TimeSpan timeout) => _thread.Join(timeout);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _stop.Cancel();
        _queue.Writer.TryComplete();
    }

    private async Task WriteAsync(Work work)
    {
        try { await _queue.Writer.WriteAsync(work, _stop.Token).ConfigureAwait(false); }
        catch (Exception ex) when (ex is OperationCanceledException or ChannelClosedException) { }
    }

    private void Run()
    {
        IStreamingRecognizer? recognizer = null;
        string shown = _draft.Render();
        _raisedStart = _draft.RaisedStart;
        try
        {
            recognizer = _open();
            while (!_stop.IsCancellationRequested)
            {
                var more = _queue.Reader.WaitToReadAsync(_stop.Token).AsTask();
                // Nothing to do for a while, for example after Pause: do not hold the model's memory.
                if (recognizer != null && Task.WaitAny([more], _idle) < 0) Release();
                if (!more.GetAwaiter().GetResult()) break;
                while (!_stop.IsCancellationRequested && _queue.Reader.TryRead(out var work))
                {
                    if (work.Audio != null) Hear(recognizer ??= _open(), work.Audio);
                    else
                    {
                        if (recognizer != null && !work.Aside) _draft.Commit(recognizer.Finish());
                        work.Edit?.Invoke(_draft);
                    }
                    Publish();
                    if (work.Rest || work.Open != null) Release();
                    if (work.Open != null) recognizer = (_open = work.Open)();
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _failed(ex); }
        finally { recognizer?.Dispose(); }

        void Release()
        {
            if (recognizer == null) return;
            _draft.Commit(recognizer.Finish());
            recognizer.Dispose();
            recognizer = null;
            Publish();
        }

        void Publish()
        {
            string text = _draft.Render();
            _raisedStart = _draft.RaisedStart;
            bool canUndo = _draft.CanUndo;
            _lastCleared = _draft.LastCleared;
            if (text == shown && canUndo == _canUndo) return;
            shown = text;
            _canUndo = canUndo;
            _changed(text);
        }
    }

    private void Hear(IStreamingRecognizer recognizer, float[] samples)
    {
        recognizer.Accept(samples);
        if (recognizer.IsEndpoint)
        {
            _draft.Commit(recognizer.Text);
            recognizer.Reset();
        }
        else _draft.SetPartial(recognizer.Text);
    }
}
