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

/// <summary>The screen thread and the clock of a phone, moved on by the test.</summary>
internal class FakeScreen
{
    private readonly ConcurrentQueue<Action> _posted = new();

    public void Post(Action action) => _posted.Enqueue(action);

    public void Until(Func<bool> done)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(clock.ElapsedMilliseconds < 5000, "timed out");
            if (_posted.TryDequeue(out var action)) action();
            else Thread.Sleep(1);
        }
    }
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
    public IStreamingRecognizer OpenModel(SpeechLanguage language) => new FakeSpeech("first", "second", "third");
    public void Post(Action action, int delayMs) { if (delayMs == 0) Post(action); }
    public void Insert(string text, bool allowOther, string unconfirmed, Action<InsertResult> done) => done(Result);
    public void Keep(string text) { }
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

/// <summary>Files of this project, for what lives in Android code and cannot run in a unit test.</summary>
internal static class Source
{
    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..");

    public static string Read(string path) => File.ReadAllText(Path.Combine(Root(), path)).ReplaceLineEndings("\n");
}

/// <summary>Tests that change the language of the texts must not run beside others.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LanguageTests
{
    public const string Name = "language";
}
