using System.Collections.Concurrent;
using OfflineDictation.Core;

namespace OfflineDictation.Tests;

public class DictationSessionTests
{
    private sealed class Fake : IStreamingRecognizer
    {
        public static readonly string[] Words = ["שלום", "פסיק", "מה", "שלומך", "END", "שורה", "חדשה", "טוב"];
        public readonly ManualResetEventSlim Gate = new(true);
        public string Text { get; private set; } = "";
        public bool IsEndpoint { get; private set; }
        public bool Disposed;
        public void Accept(float[] s)
        {
            Gate.Wait();
            string w = Words[(int)s[0]];
            if (w == "END") IsEndpoint = true; else Text += " " + w;
        }
        public void Reset() { Text = ""; IsEndpoint = false; }
        public string Finish() { string t = Text; Reset(); return t; }
        public void Dispose() => Disposed = true;
    }

    private static string FinishNow(DictationSession s)
    {
        var done = new BlockingCollection<string>();
        s.Finish(done.Add);
        Assert.True(done.TryTake(out var text, 5000));
        return text!;
    }

    [Fact]
    public void WordsAppearLiveAndAreNotDuplicatedAcrossPauses()
    {
        var shown = new ConcurrentQueue<string>();
        using var s = new DictationSession(() => new Fake(), shown.Enqueue, e => throw e);
        for (int i = 0; i < Fake.Words.Length; i++) Assert.True(s.AddAudio([i]));
        Assert.Equal("שלום, מה שלומך\nטוב", FinishNow(s));
        Assert.Contains("שלום,", shown);
        Assert.Equal("שלום, מה שלומך\nטוב", FinishNow(s));
    }

    [Fact]
    public void SpeechDuringModelLoadIsKept()
    {
        var loaded = new ManualResetEventSlim();
        using var s = new DictationSession(() => { loaded.Wait(); return new Fake(); }, _ => { }, e => throw e);
        s.AddAudio([0]);
        s.AddAudio([2]);
        loaded.Set();
        Assert.Equal("שלום מה", FinishNow(s));
    }

    [Fact]
    public void UndoWhileSpeakingThenMoreSpeech()
    {
        using var s = new DictationSession(() => new Fake(), _ => { }, e => throw e);
        s.AddAudio([0]);
        s.AddAudio([1]);
        s.Edit(d => d.Undo());
        s.AddAudio([7]);
        Assert.Equal("שלום פסיק טוב", FinishNow(s));
    }

    [Fact]
    public void FullQueueIsReportedNotSilentlyDropped()
    {
        var fake = new Fake();
        fake.Gate.Reset();
        using var s = new DictationSession(() => fake, _ => { }, e => throw e);
        int accepted = 0;
        while (accepted < DictationSession.QueueSize + 5 && s.AddAudio([0])) accepted++;
        Assert.InRange(accepted, DictationSession.QueueSize, DictationSession.QueueSize + 1);
        fake.Gate.Set();
    }

    [Fact]
    public void DisposeStopsTheThreadAndFreesTheModel()
    {
        var fake = new Fake();
        var s = new DictationSession(() => fake, _ => { }, e => throw e);
        s.AddAudio([0]);
        FinishNow(s);
        s.Dispose();
        s.Dispose();
        Assert.True(s.WaitForExit(TimeSpan.FromSeconds(5)));
        Assert.True(fake.Disposed);
        Assert.False(s.AddAudio([0]));
    }

    [Fact]
    public void AnIdleSessionReleasesTheModelAndOpensItAgainForNewSpeech()
    {
        var opened = new ConcurrentQueue<Fake>();
        using var s = new DictationSession(() => { var f = new Fake(); opened.Enqueue(f); return f; }, _ => { }, e => throw e, TimeSpan.FromMilliseconds(30));
        s.AddAudio([0]);
        Assert.True(SpinWait.SpinUntil(() => opened.Count == 1 && opened.First().Disposed, 5000));
        Assert.Equal("שלום", FinishNow(s));
        Assert.Single(opened);
        s.AddAudio([7]);
        Assert.Equal("שלום טוב", FinishNow(s));
        Assert.Equal(2, opened.Count);
    }

    [Fact]
    public void LoadFailureIsReported()
    {
        var errors = new BlockingCollection<Exception>();
        using var s = new DictationSession(() => throw new IOException("x"), _ => { }, errors.Add);
        Assert.True(errors.TryTake(out var e, 5000));
        Assert.IsType<IOException>(e);
    }
}
