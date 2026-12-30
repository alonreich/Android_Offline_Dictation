using System.Collections.Concurrent;
using OfflineDictation.Core;

namespace OfflineDictation.Tests.Regression;

/// <summary>Says one word for every chunk of sound. The number in the chunk picks the word.</summary>
internal sealed class FakeSpeech(params string[] words) : IStreamingRecognizer
{
    public string Text { get; private set; } = "";
    public bool IsEndpoint => false;
    public void Accept(float[] samples) => Text = (Text + " " + words[(int)samples[0] % words.Length]).Trim();
    public void Reset() => Text = "";
    public string Finish() { string t = Text; Text = ""; return t; }
    public void Dispose() { }
}

/// <summary>Like the real model: the newest word comes out only when Finish adds silence behind it.</summary>
internal sealed class LateSpeech(params string[] words) : IStreamingRecognizer
{
    private readonly List<string> _heard = [];

    public string Text => string.Join(' ', _heard.SkipLast(1));
    public bool IsEndpoint => false;
    public void Accept(float[] samples) => _heard.Add(words[(int)samples[0] % words.Length]);
    public void Reset() => _heard.Clear();
    public string Finish() { string t = string.Join(' ', _heard); _heard.Clear(); return t; }
    public void Dispose() { }
}

/// <summary>The screen thread and the clock of a phone, moved on by the test.</summary>
internal class FakeScreen
{
    private readonly ConcurrentQueue<Action> _posted = new();

    public void Post(Action action) => _posted.Enqueue(action);

    public void RunPosted() { while (_posted.TryDequeue(out var action)) action(); }

    public void Until(Func<bool> done)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(clock.ElapsedMilliseconds < 5000, "timed out");
            if (_posted.TryDequeue(out var action)) action();
            else Idle();
        }
    }

    protected virtual void Idle() => Thread.Sleep(1);
}

internal sealed class FakeDictationPhone : FakeScreen, IDictationPlatform
{
    private sealed class Mic(Action stopped) : IDisposable
    {
        public void Dispose() => stopped();
    }

    public Func<float[], bool> Speak = _ => false;
    public Action<MicProblem> Problem = _ => { };
    public int Mics;
    public InsertResult Result = InsertResult.Arrived;
    public long NowMs { get; set; }
    public Func<IStreamingRecognizer> Model = () => new FakeSpeech("first", "second", "third");
    /// <summary>Takes the place of Result when the test wants real fields.</summary>
    public Action<InsertRequest, Action<InsertResult>>? Write;
    public readonly List<string> Kept = [];
    private readonly List<(long At, Action Run, bool Short)> _later = [];

    public IStreamingRecognizer OpenModel(SpeechLanguage language) => Model();
    public void Keep(string text) => Kept.Add(text);

    public void Insert(InsertRequest request, Action<InsertResult> done)
    {
        if (Write != null) Write(request, done);
        else done(Result);
    }

    public void Post(Action action, int delayMs)
    {
        if (delayMs == 0) Post(action);
        else lock (_later) _later.Add((NowMs + delayMs, action, delayMs <= DictationViewModel.LastSoundMs));
    }

    /// <summary>Time passes on a phone too: while a test only waits, the short wait for the last piece of sound comes to its end.</summary>
    protected override void Idle()
    {
        (long At, Action Run, bool Short) next;
        lock (_later)
        {
            next = _later.Where(x => x.Short).OrderBy(x => x.At).FirstOrDefault();
            if (next.Run != null) _later.Remove(next);
        }
        if (next.Run == null)
        {
            Thread.Sleep(1);
            return;
        }
        NowMs = Math.Max(NowMs, next.At);
        next.Run();
    }

    /// <summary>Moves the clock on and runs what was planned for that time.</summary>
    public void Wait(long ms)
    {
        NowMs += ms;
        (long At, Action Run, bool Short)[] due;
        lock (_later)
        {
            due = [.. _later.Where(x => x.At <= NowMs).OrderBy(x => x.At)];
            _later.RemoveAll(x => x.At <= NowMs);
        }
        foreach (var (_, run, _) in due) run();
        RunPosted();
    }
    public int QuestionMs(int atLeast) => atLeast;

    public IDisposable StartMic(Func<float[], bool> heard, Action<MicProblem> problem)
    {
        (Speak, Problem) = (heard, problem);
        Mics++;
        return new Mic(() => Mics--);
    }

    public DictationViewModel Said(string word = "First")
    {
        var box = new DictationViewModel(this, SpeechLanguage.English);
        Speak([0]);
        Until(() => box.State.Text == word);
        return box;
    }
}

internal sealed class FakeNotePhone : FakeScreen, IVoiceNotePlatform
{
    public string Word = "quick";
    public SpeechLanguage DetectLanguage(float[] samples) => SpeechLanguage.English;
    public IStreamingRecognizer OpenModel(SpeechLanguage language) => new FakeSpeech(Word);
    public bool HasAccurateModel(SpeechLanguage language) => false;
    public IAccurateModel OpenAccurateModel(CancellationToken stop) => throw new NotSupportedException();
}

/// <summary>A made-up file in the voice note folder.</summary>
internal sealed record FakeRecording(DateTime At, DateOnly? NameDay = null, double Seconds = 5, string Name = "") : IRecording;

/// <summary>Text fields of other apps, written with the real InsertWriter.</summary>
internal sealed class FakeFields
{
    public readonly Dictionary<int, string> Texts = [];
    public int Front;
    /// <summary>Whether what is written lands, and whether the look afterwards can see it.</summary>
    public bool Lands = true, Seen = true;
    public Action BeforeRead = () => { };
    /// <summary>What the field makes of the text it gets, such as a space for every line break.</summary>
    public Func<string, string> Changes = text => text;
    private bool _written;

    public void Write(InsertRequest request, Action<InsertResult> done)
    {
        int node = Front;
        _written = false;
        var result = InsertWriter.Write(request, new TargetField("chat", 7, 1, node),
            _ =>
            {
                BeforeRead();
                return _written && !Seen ? null : new Around(Texts[node], "");
            },
            text =>
            {
                _written = true;
                if (Lands) Texts[node] += Changes(text);
            }, () => true, () => Task.CompletedTask).GetAwaiter().GetResult();
        done(result);
    }
}

/// <summary>Files of this project, for what lives in Android code and cannot run in a unit test.</summary>
internal static class Source
{
    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..");

    public static string At(string path) => Path.GetFullPath(Path.Combine(Root(), path));

    public static string Read(string path) => File.ReadAllText(At(path)).ReplaceLineEndings("\n");
}

/// <summary>Tests that change the language of the texts must not run beside others.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LanguageTests
{
    public const string Name = "language";
}
