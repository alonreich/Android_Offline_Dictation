using System.Collections.Concurrent;
using OfflineDictation.Core;

namespace OfflineDictation.Tests;

public class VoiceNoteTests
{
    private sealed class Quick(string word) : IStreamingRecognizer
    {
        public string Text { get; private set; } = "";
        public bool IsEndpoint => false;
        public void Accept(float[] s) => Text = word;
        public void Reset() => Text = "";
        public string Finish() { string t = Text; Text = ""; return t; }
        public void Dispose() { }
    }

    private sealed class Accurate(Phone phone) : IAccurateModel
    {
        private int _n;
        public string Transcribe(float[] s, CancellationToken stop)
        {
            phone.Hold.Wait(stop);
            return $"טוב{++_n}.";
        }
        public void Dispose() => phone.Freed++;
    }

    private sealed class Phone : IVoiceNotePlatform
    {
        private readonly ConcurrentQueue<Action> _posted = new();
        public readonly ManualResetEventSlim Hold = new(true);
        public int Opened, Freed;
        public SpeechLanguage Spoken = SpeechLanguage.Hebrew;
        public SpeechLanguage DetectLanguage(float[] s) => Spoken;
        public IStreamingRecognizer OpenModel(SpeechLanguage l) => new Quick(l == SpeechLanguage.Hebrew ? "מהיר" : "quick");
        public bool HasAccurateModel(SpeechLanguage l) => l == SpeechLanguage.Hebrew;
        public IAccurateModel OpenAccurateModel(CancellationToken stop) { Opened++; return new Accurate(this); }
        public void Post(Action a) => _posted.Enqueue(a);
        public void Until(Func<bool> done)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!done())
            {
                Assert.True(clock.ElapsedMilliseconds < 5000, "timed out");
                if (_posted.TryDequeue(out var a)) a(); else Thread.Sleep(1);
            }
        }
    }

    private static Func<float[]> Seconds(int n) => () => new float[n * AudioTools.Rate];

    [Fact]
    public void ShortHebrewNoteShowsQuickTextThenTheAccurateOne()
    {
        var phone = new Phone();
        phone.Hold.Reset();
        using var note = new VoiceNoteViewModel(phone, Seconds(10));
        phone.Until(() => note.State.Status.Contains("Improving"));
        Assert.Equal("מהיר", note.State.Text);
        phone.Hold.Set();
        phone.Until(() => note.State.Status == "Done");
        Assert.Equal("טוב1.", note.State.Text);
        Assert.Equal(1, phone.Freed);
    }

    [Fact]
    public void LongNoteWaitsForTheImproveButton()
    {
        var phone = new Phone();
        using var note = new VoiceNoteViewModel(phone, Seconds(120));
        phone.Until(() => note.State.CanImprove);
        Assert.Equal(0, phone.Opened);
        note.Improve();
        phone.Until(() => note.State.Status == "Done");
        Assert.StartsWith("טוב1. טוב2.", note.State.Text);
    }

    [Fact]
    public void SwitchingToEnglishDropsTheOldWork()
    {
        var phone = new Phone();
        phone.Hold.Reset();
        using var note = new VoiceNoteViewModel(phone, Seconds(10));
        phone.Until(() => note.State.Status.Contains("Improving"));
        note.SwitchTo(SpeechLanguage.English);
        phone.Hold.Set();
        phone.Until(() => note.State.Status == "Done");
        Assert.Equal("quick", note.State.Text);
        Assert.False(note.State.CanImprove);
    }

    [Fact]
    public void LanguageIsDetectedAndTheUserCanOverruleIt()
    {
        var phone = new Phone { Spoken = SpeechLanguage.English };
        using var note = new VoiceNoteViewModel(phone, Seconds(10));
        Assert.Null(note.State.Language);
        phone.Until(() => note.State.Status == "Done");
        Assert.Equal((SpeechLanguage.English, "quick"), (note.State.Language, note.State.Text));
        note.SwitchTo(SpeechLanguage.Hebrew);
        phone.Until(() => note.State.Status == "Done");
        Assert.Equal((SpeechLanguage.Hebrew, "טוב1."), (note.State.Language, note.State.Text));
    }

    [Fact]
    public void LockingStopsTheWorkAndUnlockingContinuesFromTheSamePart()
    {
        var phone = new Phone();
        phone.Hold.Reset();
        using var note = new VoiceNoteViewModel(phone, Seconds(10));
        phone.Until(() => note.State.Status.Contains("Improving"));
        Assert.True(note.State.Busy);
        note.Lock();
        Assert.False(note.State.Busy);
        phone.Until(() => phone.Freed == 1);
        Assert.Equal("מהיר", note.State.Text);
        phone.Hold.Set();
        note.Unlock();
        phone.Until(() => note.State.Status == "Done");
        Assert.Equal("טוב1.", note.State.Text);
        Assert.Equal(2, phone.Opened);
    }

    [Fact]
    public void LockingAFinishedNoteChangesNothing()
    {
        var phone = new Phone();
        using var note = new VoiceNoteViewModel(phone, Seconds(10));
        phone.Until(() => note.State.Status == "Done");
        note.Lock();
        note.Unlock();
        Assert.Equal("Done", note.State.Status);
        Assert.Equal(1, phone.Opened);
    }

    [Fact]
    public void ClosingKeepsTheTextAndImproveContinues()
    {
        var phone = new Phone();
        var memory = new NoteMemory();
        phone.Hold.Reset();
        using (var closed = new VoiceNoteViewModel(phone, Seconds(10), memory)) phone.Until(() => closed.State.Status == "Ready to copy. Improving…");
        using var note = new VoiceNoteViewModel(phone, Seconds(10), memory);
        Assert.Equal((false, true, "מהיר"), (note.State.Busy, note.State.CanImprove, note.State.Text));
        phone.Hold.Set();
        note.Improve();
        phone.Until(() => note.State.Status == "Done");
        Assert.Equal("טוב1.", note.State.Text);
    }

    [Fact]
    public void GoingBackToALanguageOrANoteDoesNoWorkAgain()
    {
        var phone = new Phone();
        var memory = new NoteMemory();
        int decoded = 0;
        float[] Decode() { decoded++; return new float[10 * AudioTools.Rate]; }
        using (var note = new VoiceNoteViewModel(phone, Decode, memory))
        {
            phone.Until(() => note.State.Status == "Done");
            note.SwitchTo(SpeechLanguage.English);
            phone.Until(() => note.State.Status == "Done");
            note.SwitchTo(SpeechLanguage.Hebrew);
            Assert.Equal(("Done", "טוב1."), (note.State.Status, note.State.Text));
        }
        using var again = new VoiceNoteViewModel(phone, Decode, memory);
        Assert.Equal(("Done", "טוב1.", SpeechLanguage.Hebrew), (again.State.Status, again.State.Text, again.State.Language));
        Assert.Equal((1, 1), (decoded, phone.Opened));
    }

    [Fact]
    public void AFailureCanBeTriedAgainButATooLongRecordingCannot()
    {
        var phone = new Phone();
        bool broken = true;
        using var note = new VoiceNoteViewModel(phone, () => broken ? throw new IOException() : new float[10 * AudioTools.Rate]);
        phone.Until(() => note.State.CanRetry);
        broken = false;
        note.Retry();
        phone.Until(() => note.State.Status == "Done");
        using var tooLong = new VoiceNoteViewModel(phone, () => throw new RecordingTooLongException());
        phone.Until(() => tooLong.State.Status.Contains("15 minutes"));
        Assert.False(tooLong.State.CanRetry);
    }

    [Fact]
    public void UnreadableFileIsReported()
    {
        var phone = new Phone();
        using var note = new VoiceNoteViewModel(phone, () => throw new IOException());
        phone.Until(() => note.State.Status.Contains("could not be read"));
    }

    [Fact]
    public void ResamplingKeepsSpeechAndRemovesHighSounds()
    {
        static float Level(double hz)
        {
            var input = new short[48000];
            for (int i = 0; i < input.Length; i++) input[i] = (short)(16000 * Math.Sin(2 * Math.PI * hz * i / 48000));
            var o = AudioTools.To16k(input, 48000);
            Assert.Equal(16000, o.Length);
            return o.AsSpan(2000, 12000).ToArray().Max(Math.Abs);
        }
        Assert.InRange(Level(1000), 0.47f, 0.50f);
        Assert.InRange(Level(12000), 0f, 0.005f);
    }

    [Fact]
    public void SplittingLosesNothingAndCutsInTheQuietPart()
    {
        var s = new float[70 * AudioTools.Rate];
        Array.Fill(s, 0.5f);
        s.AsSpan(24 * AudioTools.Rate, AudioTools.Rate).Clear();
        var pieces = AudioTools.Split(s);
        Assert.InRange(pieces[0].End.Value, 24 * AudioTools.Rate, 25 * AudioTools.Rate);
        Assert.Equal(0, pieces[0].Start.Value);
        for (int i = 1; i < pieces.Count; i++) Assert.Equal(pieces[i - 1].End, pieces[i].Start);
        Assert.Equal(s.Length, pieces[^1].End.Value);
        Assert.Empty(AudioTools.Split([]));
    }

    [Theory]
    [InlineData("15:57", 15, 57)]
    [InlineData("3:57 PM", 15, 57)]
    [InlineData("12:05 AM", 0, 5)]
    [InlineData("3:57 אחה״צ", 15, 57)]
    public void ReadsTimes(string text, int hour, int minute) => Assert.Equal(new TimeOnly(hour, minute), VoiceNoteFinder.ReadTime(text));

    private sealed record Saved(string Name, DateTime At, double Seconds) : IRecording
    {
        public DateOnly? NameDay => VoiceNoteFinder.NameDay(Name);
    }

    private static List<Saved> Fits(ShownNote note, params Saved[] files) => VoiceNoteFinder.Pick(note, VoiceNoteFinder.Find(note, files, f => f.Seconds)).Files;

    private static readonly DateTime Today = new(2026, 12, 29);

    private static string Names(ShownNote note, params Saved[] files) => string.Join(',', Fits(note, files).Select(f => f.Name));

    [Fact]
    public void FindsEveryFileWithThatTimeAndLength()
    {
        Saved a = new("a", Today.AddHours(15.95), 34.4), b = new("b", Today.AddHours(15.95), 12), c = new("c", Today.AddHours(9), 34.4), old = a with { Name = "old", At = a.At.AddDays(-20) };
        ShownNote Shown(params int[] lengths) => new(new TimeOnly(15, 57), lengths);
        Assert.Equal("a", Names(Shown(34), a, b, c));
        Assert.Equal("a,old", Names(Shown(34), old, a));
        Assert.Equal("", Names(Shown(20), a, b, c));
        Assert.Equal("", Names(Shown(), a));
        Assert.Equal("", Names(Shown(0), a));
    }

    [Fact]
    public void TheDayOnTheScreenDecides()
    {
        Saved now = new("now", Today.AddHours(15.95), 34.4), old = now with { Name = "old", At = now.At.AddDays(-20) };
        var note = new ShownNote(new TimeOnly(15, 57), [34], new DateOnly(2026, 12, 9));
        Assert.Equal("old", Names(note, now, old));
        Assert.Equal("", Names(note, now));
    }

    [Fact]
    public void ExactLengthSeparatesLookAlikes()
    {
        Saved a = new("a", Today.AddHours(15.95), 34.4), b = a with { Name = "b", Seconds = 33.6 };
        Assert.Equal("b", Names(new(new TimeOnly(15, 57), [34], Exact: 33.62), a, b));
        Assert.Equal(3, Names(new(new TimeOnly(15, 57), [34], Exact: 30), a, b).Length);
    }

    [Fact]
    public void ALateDownloadIsFoundByTheDayInItsName()
    {
        Saved a = new("PTT-20261209-WA0001.opus", Today, 34.4), other = a with { Name = "PTT-20261208-WA0002.opus" }, near = a with { Name = "PTT-20261209-WA0003.opus", Seconds = 33.9 };
        string Late(ShownNote note) => string.Join(',', Fits(note, a, other, near).Select(f => f.Name[15..19]));
        var shown = new ShownNote(new TimeOnly(8, 0), [34], new DateOnly(2026, 12, 9));
        Assert.Equal("0001,0003", Late(shown));
        Assert.Equal("0001", Late(shown with { Exact = 34.41 }));
        Assert.Equal("", Late(shown with { Day = null }));
        Assert.Null(VoiceNoteFinder.NameDay("AUD-20261209-WA0001.opus"));
        Assert.Null(VoiceNoteFinder.NameDay("PTT-20269909-WA0001.opus"));
    }

    [Fact]
    public void TheSendingTimeIsNotALength() =>
        Assert.Equal("", Names(new(new TimeOnly(5, 7), [307, 12]), new Saved("five minutes", Today.AddMinutes(307), 307)));

    [Theory]
    [InlineData(null)]
    [InlineData("2026-12-28")]
    public void MidnightIsNotADayApart(string? day) =>
        Assert.Equal("n", Names(new(new TimeOnly(23, 59), [5], day == null ? null : DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture)), new Saved("n", Today.AddMinutes(1), 5)));

    [Theory]
    [InlineData("Today", "2026-12-29")]
    [InlineData("היום", "2026-12-29")]
    [InlineData("Yesterday", "2026-12-28")]
    [InlineData("אתמול", "2026-12-28")]
    [InlineData("Sunday", "2026-12-27")]
    [InlineData("יום ראשון", "2026-12-27")]
    [InlineData("Tuesday", "2026-12-22")]
    [InlineData("December 9, 2026", "2026-12-09")]
    [InlineData("9 December 2025", "2025-12-09")]
    [InlineData("Wed, Dec 9", "2026-12-09")]
    [InlineData("Dec 30", "2025-12-30")]
    [InlineData("9 בדצמבר 2026", "2026-12-09")]
    [InlineData("February 30, 2026", null)]
    [InlineData("3/4/2026", null)]
    [InlineData("see you on Sunday at the office", null)]
    [InlineData("Messages are end-to-end encrypted", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ReadsDateLabels(string? text, string? expected) =>
        Assert.Equal(expected, ChatDay.Read(text, DateOnly.FromDateTime(Today))?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void ReadsOpusLength()
    {
        byte[] head = [.. "OggS"u8, .. new byte[24], .. "OpusHead"u8, 1, 1, 0x38, 0x01, 0, 0, 0, 0];
        byte[] tail = [1, 2, .. "OggS"u8, 0, 4, .. BitConverter.GetBytes(48000L * 7 + 312), 0, 0, 0, 0];
        Assert.Equal(7.0, AudioTools.OpusSeconds(head, tail));
        Assert.Null(AudioTools.OpusSeconds(head, [1, 2, 3]));
    }
}
