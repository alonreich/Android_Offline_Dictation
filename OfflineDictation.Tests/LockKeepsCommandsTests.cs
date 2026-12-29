using System.Collections.Concurrent;
using OfflineDictation.Core;

namespace OfflineDictation.Tests;

public class LockKeepsCommandsTests
{
    private sealed class Whole : IStreamingRecognizer
    {
        public string Text { get; private set; } = "";
        public bool IsEndpoint => false;
        public void Accept(float[] s) => Text = "do enter and so forth";
        public void Reset() => Text = "";
        public string Finish() { string t = Text; Text = ""; return t; }
        public void Dispose() { }
    }

    [Fact]
    public void ReleasingTheModelDoesNotTurnACommandBackIntoAWord()
    {
        var shown = new ConcurrentQueue<string>();
        using var s = new DictationSession(() => new Whole(), shown.Enqueue, e => throw e);
        s.AddAudio([0]);
        s.Rest();
        var done = new BlockingCollection<string>();
        s.Finish(done.Add);
        Assert.True(done.TryTake(out var text, 5000));
        Assert.Equal("Do\nAnd so forth", text);
    }
}
