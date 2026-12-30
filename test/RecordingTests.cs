using OfflineDictation.Core;

namespace OfflineDictation.Tests.Regression;

public class RecordingTests
{
    private readonly List<string> _dropped = [];
    private readonly SharedRecordings<string> _waiting;

    public RecordingTests() => _waiting = new(_dropped.Add);

    [Fact] // Issue 7: a recording shared while the box was open was thrown away.
    public void ASharedRecordingWaitsAndIsTakenOnce()
    {
        Assert.True(_waiting.Arrived(_waiting.Begin(), "a", 0));
        Assert.True(_waiting.Waits);
        Assert.Equal("a", _waiting.Take(1000));
        Assert.Null(_waiting.Take(1000));
        Assert.Empty(_dropped);
    }

    [Fact]
    public void TheNewestShareWinsAlsoWhenTheOlderOneOpensLater()
    {
        int first = _waiting.Begin(), second = _waiting.Begin();
        Assert.True(_waiting.Arrived(second, "new", 0));
        Assert.False(_waiting.Arrived(first, "old", 0));
        Assert.Equal(["old"], _dropped);
        _waiting.Arrived(_waiting.Begin(), "newest", 0);
        Assert.Equal(["old", "new"], _dropped);
        Assert.Equal("newest", _waiting.Take(0));
    }

    [Fact]
    public void ALockDropsWhatWaitsAndWhatOpensTooLateAndSaysSoOnce()
    {
        _waiting.Arrived(_waiting.Begin(), "waiting", 0);
        int opening = _waiting.Begin();
        _waiting.Lock();
        Assert.False(_waiting.Arrived(opening, "late", 0));
        Assert.Equal(["waiting", "late"], _dropped);
        Assert.Null(_waiting.Take(0));
        Assert.True(_waiting.TakeLost());
        Assert.False(_waiting.TakeLost());
        _waiting.Lock();
        Assert.False(_waiting.TakeLost());
    }

    [Fact]
    public void AFailedShareLeavesTheOlderOneWaiting()
    {
        _waiting.Arrived(_waiting.Begin(), "a", 0);
        _waiting.Failed(_waiting.Begin());
        Assert.Equal("a", _waiting.Take(0));
        _waiting.Lock();
        Assert.False(_waiting.TakeLost());
    }

    [Fact]
    public void AForgottenRecordingDoesNotOpenMuchLater()
    {
        _waiting.Arrived(_waiting.Begin(), "a", 0);
        Assert.Null(_waiting.Take(SharedRecordings<string>.LongestWaitMs + 1));
        Assert.Equal(["a"], _dropped);
    }

    [Fact] // One address used again for other sound must not bring back the old text.
    public void TheKeyFollowsTheSoundNotTheAddress()
    {
        static string Key(params byte[] sound) => RecordingKey.Of(sound.Length, () => new MemoryStream(sound));
        Assert.Equal(Key(1, 2, 3), Key(1, 2, 3));
        Assert.NotEqual(Key(1, 2, 3), Key(1, 2, 4));
        // It cannot be read twice, so it is never the same and never read here.
        static string Once() => RecordingKey.Of(-1, () => throw new InvalidOperationException());
        Assert.NotEqual(Once(), Once());
        Assert.NotEqual(RecordingKey.Of(long.MaxValue, () => throw new InvalidOperationException()), Once());
    }

    [Fact]
    public void AClosedNoteTakesNoLateText()
    {
        var phone = new FakeNotePhone();
        var memory = new NoteMemory();
        using var sound = new ManualResetEventSlim();
        var late = new VoiceNoteViewModel(phone, () => { sound.Wait(); return new float[AudioTools.Rate]; }, memory);
        bool changed = false;
        late.Changed += _ => changed = true;
        late.Dispose();
        phone.Word = "other";
        sound.Set();
        using var note = new VoiceNoteViewModel(phone, () => new float[AudioTools.Rate], new NoteMemory());
        phone.Until(() => note.State.Status == "Done");
        Assert.Equal((false, "", "other"), (changed, late.State.Text, note.State.Text));
    }

    [Fact] // Issue 11: a long note showed one unchanged status.
    public void ALongNoteSaysWhichPartItReads()
    {
        var phone = new FakeNotePhone();
        var seen = new List<string>();
        using var note = new VoiceNoteViewModel(phone, () => new float[70 * AudioTools.Rate]);
        note.Changed += s => seen.Add(s.Status);
        phone.Until(() => note.State.Status == "Done");
        Assert.Equal(["Transcribing part 1 of 4…", "Transcribing part 2 of 4…", "Transcribing part 3 of 4…", "Transcribing part 4 of 4…"], seen.Where(s => s.Contains("part")).Distinct());
    }
}
