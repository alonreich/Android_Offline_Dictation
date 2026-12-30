using OfflineDictation.Core;

namespace OfflineDictation.Tests.Regression;

/// <summary>The bugs of the fifth audit (2026-12-30): matching, decoding and sharing of voice notes. The numbers are those of that list. All recordings are made up.</summary>
[Collection(LanguageTests.Name)]
public class FifthAuditTests
{
    private const string Android = "OfflineDictation.Android/";
    private static readonly string Notes = Source.Read(Android + "DictationService.VoiceNotes.cs"), Share = Source.Read(Android + "ShareActivity.cs"), Sound = Source.Read(Android + "SoundFile.cs");
    private static readonly DateOnly Sent = new(2026, 12, 9);
    private static readonly DateTime SentAt = new(2026, 12, 9, 15, 57, 0), Later = new(2026, 12, 29, 9, 0, 0);

    private static ShownNote Note(double? exact = null, params int[] lengths) => new(new TimeOnly(15, 57), lengths.Length > 0 ? lengths : [34], Sent, exact);

    private static (string Names, bool Sure) Search(ShownNote note, bool everywhere, params FakeRecording[] files)
    {
        var (found, sure) = VoiceNoteFinder.Pick(note, VoiceNoteFinder.Find(note, files, f => f.Seconds, everywhere), everywhere);
        return (string.Join(',', found.Select(f => f.Name)), sure);
    }

    private static readonly FakeRecording OnTime = new(SentAt.AddSeconds(20), Sent, 34.4, "on time"), Late = new(Later, Sent, 33.62, "late"),
        LateToo = new(Later.AddMinutes(-1), Sent, 34.3, "late too");

    [Fact] // Issue 1: the file on time was opened without a question, although only the late one had the exact length.
    public void TheExactLengthDecidesBetweenOnTimeAndLate()
    {
        Assert.Equal(("late", true), Search(Note(33.62), false, OnTime, Late));
        Assert.Equal(("on time", true), Search(Note(34.4), false, OnTime, Late));
    }

    [Fact]
    public void ADoubtfulRecordingIsAskedAboutNeverOpened()
    {
        Assert.Equal(("on time", false), Search(Note(33.62), false, OnTime));
        Assert.Equal(("late,on time", false), Search(Note(33.62), false, OnTime with { Seconds = 33.6 }, Late));
        // Without the exact length nothing tells these two apart.
        Assert.False(Search(Note(), false, OnTime, Late).Sure);
        Assert.Contains("fits.Count == 1 && sure && !choose", Notes);
    }

    [Fact] // Short notes often have the same length: another one of that day must not lead to a question each time.
    public void AnotherNoteOfTheSameDayDoesNotRaiseAQuestion()
    {
        var evening = OnTime with { At = SentAt.AddHours(3), Name = "evening" };
        Assert.Equal(("on time", true), Search(Note(), false, OnTime, evening));
        Assert.Equal(("evening", true), Search(Note(), false, evening));
        // Saved before it was sent: impossible.
        Assert.Equal(("", false), Search(Note(), false, OnTime with { At = SentAt.AddHours(-3) }));
    }

    [Theory] // Issue 3: the position of a paused note was searched as its length.
    [InlineData(new[] { 12 }, 12_300.0, 34_400.0, new[] { 34 }, 34.4)]
    [InlineData(new[] { 12, 34 }, 12_300.0, 34_400.0, new[] { 34 }, 34.4)]
    [InlineData(new[] { 34 }, 0.0, 34_400.0, new[] { 34 }, 34.4)]
    [InlineData(new int[0], 0.0, 34_400.0, new[] { 34 }, 34.4)]
    // Whole seconds are not exact.
    [InlineData(new[] { 12 }, 12_000.0, 34_000.0, new[] { 34 }, null)]
    // Nothing agrees: the bar may count in something else.
    [InlineData(new[] { 34 }, 5_000.0, 100_000.0, new[] { 34 }, null)]
    [InlineData(new[] { 34 }, 0.0, 100.0, new[] { 34 }, null)]
    public void APausedNoteKeepsItsLength(int[] numbers, double position, double length, int[] lengths, double? exact)
    {
        var note = VoiceNoteFinder.Shown(new TimeOnly(15, 57), numbers, position, length);
        Assert.Equal(lengths, note.Lengths);
        Assert.Equal(exact, note.Exact);
        Assert.Contains("VoiceNoteFinder.Shown(sent, [.. lengths.Distinct()], range?.Current, range?.Max)", Source.Read(Android + "WhatsAppNotes.cs"));
    }

    [Fact] // Issue 4
    public void WrongNoteOffersTheOtherLateDownloads()
    {
        var otherDay = OnTime with { At = SentAt.AddDays(-7), NameDay = Sent.AddDays(-7), Name = "other day" };
        Assert.Equal(("late,late too,on time,other day", false), Search(Note(33.62), true, otherDay, OnTime, Late, LateToo));
        Assert.Contains("service.Search(() => note, choose: true, except: saved)", Notes);
        Assert.Contains("everywhere: choose", Notes);
    }

    [Fact] // Issue 6: a note downloaded today was called "Today".
    public void TheDayIsTheSendingDay()
    {
        Assert.Equal((Sent, true), (Late.SentDay(), Late.CameLate()));
        Assert.Equal((Sent, false), (OnTime.SentDay(), OnTime.CameLate()));
        // No name, or a name from the future: only the saving time is left.
        Assert.Equal(new DateOnly(2026, 12, 29), (Late with { NameDay = null }).SentDay());
        Assert.Equal(new DateOnly(2026, 12, 29), (Late with { NameDay = new(2027, 1, 1) }).SentDay());
        // Just after midnight it still belongs to the day before.
        Assert.Equal(Sent, new FakeRecording(SentAt.Date.AddDays(1).AddMinutes(1), Sent).SentDay());
        Assert.Equal(DayDetail.Day, DayLabel.For(Late, [Late]));
        // Two of one day show when they were saved.
        Assert.Equal((DayDetail.Time, DayDetail.Time), (DayLabel.For(Late, [Late, LateToo]), DayLabel.For(OnTime, [OnTime, Late])));
        Assert.Contains("DayName(saved, saved.CameLate() ? DayDetail.Day : DayDetail.Time)", Notes);
    }

    [Fact] // Issue 8
    public void RecordingsOfOneDayAskForTheTime()
    {
        var other = OnTime with { At = SentAt.AddDays(-7), NameDay = null };
        Assert.Equal((Choice.Time, Choice.Day, Choice.OnlyOne), (DayLabel.Between([OnTime, Late]), DayLabel.Between([OnTime, other]), DayLabel.Between([OnTime])));
        Assert.Contains("Choice.Time => Words.Get(\"Which time?\")", Notes);
    }

    [Fact] // Issue 9
    public void TheSameAdviceIsNotGivenTwice()
    {
        var missed = new LastMiss();
        Assert.False(missed.Again(Note()));
        // The date label may be gone by now.
        Assert.True(missed.Again(Note() with { Day = null }));
        Assert.False(missed.Again(Note(null, 12)));
        missed.Forget();
        Assert.False(missed.Again(Note(null, 12)));
        Assert.Contains("_missed.Forget();", Source.Read(Android + "DictationService.Lock.cs"));
        Assert.Contains("_missed.Again(note) ? \"Could not find it. Hold the note, tap Share, then Transcribe\"", Notes);
    }

    [Fact] // Issue 13
    public void AFileThatCannotBeReadIsSkipped()
    {
        int unreadable = 0;
        var length = VoiceNoteFinder.SkipUnreadable<FakeRecording>(f => f.Name == "gone" ? throw new FileNotFoundException() : f.Seconds, () => unreadable++);
        var found = VoiceNoteFinder.Find(Note(), [OnTime with { Name = "gone" }, OnTime], length);
        Assert.Equal(("on time", 1), (Assert.Single(found).File.Name, unreadable));
        Assert.Contains("VoiceNoteFinder.SkipUnreadable<SavedNote>", Source.Read(Android + "WhatsAppNotes.cs"));
    }

    /// <summary>A decoder that works until it is told to stop, like the one for a long recording.</summary>
    private sealed class Decoder
    {
        public readonly ManualResetEventSlim Started = new(), Stopped = new(), Finish = new();
        public int Runs;

        public float[] Decode(Action<int> percent, CancellationToken stop)
        {
            Interlocked.Increment(ref Runs);
            percent(40);
            Started.Set();
            try { Finish.Wait(stop); }
            catch (OperationCanceledException)
            {
                Stopped.Set();
                throw;
            }
            return new float[AudioTools.Rate];
        }
    }

    [Fact] // Issue 2: a closed note went on decoding for a minute.
    public void ClosingANoteStopsItsDecoderAndNoOther()
    {
        var phone = new FakeNotePhone();
        Decoder first = new(), second = new();
        var closed = new VoiceNoteViewModel(phone, first.Decode);
        using var open = new VoiceNoteViewModel(phone, second.Decode);
        phone.Until(() => first.Started.IsSet && second.Started.IsSet);
        bool changed = false;
        closed.Changed += _ => changed = true;
        // Its progress is already on the way to the screen.
        closed.Dispose();
        Assert.True(first.Stopped.Wait(2000));
        phone.RunPosted();
        Assert.Equal((false, false), (changed, second.Stopped.IsSet));
        second.Finish.Set();
        phone.Until(() => open.State.Status == "Done");
        Assert.Equal("quick", open.State.Text);
    }

    [Fact] // A decoder that was stopped by a lock is not remembered as a failure or as the whole sound.
    public void ALockStopsTheDecoderAndUnlockStartsItAgain()
    {
        var phone = new FakeNotePhone();
        var decoder = new Decoder();
        using var note = new VoiceNoteViewModel(phone, decoder.Decode);
        phone.Until(() => note.State.Status == "Opening… 40%");
        note.Lock();
        Assert.True(decoder.Stopped.Wait(2000));
        phone.RunPosted();
        Assert.Equal(("Stopped while the phone was locked", false, false), (note.State.Status, note.State.Busy, note.State.CanRetry));
        decoder.Finish.Set();
        note.Unlock();
        phone.Until(() => note.State.Status == "Done");
        Assert.Equal(("quick", 2), (note.State.Text, decoder.Runs));
    }

    private sealed class CountingSpeech(Action heard) : IStreamingRecognizer
    {
        public string Text => "word";
        public bool IsEndpoint => false;
        public void Accept(float[] samples) => heard();
        public void Reset() { }
        public string Finish() => "word";
        public void Dispose() { }
    }

    private sealed class CountingPhone(Action heard) : FakeScreen, IVoiceNotePlatform
    {
        public SpeechLanguage DetectLanguage(float[] samples) => SpeechLanguage.English;
        public IStreamingRecognizer OpenModel(SpeechLanguage language) => new CountingSpeech(heard);
        public bool HasAccurateModel(SpeechLanguage language) => false;
        public IAccurateModel OpenAccurateModel(CancellationToken stop) => throw new NotSupportedException();
    }

    [Fact]
    public void ClosingANoteStopsTheReadingWithinOneSecondOfSound()
    {
        int heard = 0;
        using SemaphoreSlim go = new(3), came = new(0);
        var phone = new CountingPhone(() =>
        {
            Interlocked.Increment(ref heard);
            came.Release();
            go.Wait(5000);
        });
        var note = new VoiceNoteViewModel(phone, () => new float[20 * AudioTools.Rate]);
        for (int i = 0; i < 4; i++) Assert.True(came.Wait(5000));
        note.Dispose();
        go.Release(100);
        Assert.False(came.Wait(200));
        phone.RunPosted();
        Assert.Equal((4, ""), (heard, note.State.Text));
    }

    [Fact]
    public void AStoppedNoteDoesNotGoOnWithResampling()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => AudioTools.To16k(new short[48000], 48000, stop.Token));
        Assert.Contains("AsSpan(mono), rate, stop)", Sound);
        Assert.Matches(@"for \(bool sent = false; ;\)\s+\{\s+stop\.ThrowIfCancellationRequested\(\);", Sound);
    }

    [Fact] // Issue 5: one packet at a time, and one unchanged word for more than a minute.
    public void ALongRecordingIsDecodedAheadAndShowsHowFarItIs()
    {
        Assert.Contains("while (!sent && codec.DequeueInputBuffer(0) is >= 0 and var input)", Sound);
        // Many packets at once where the phone can do it; a failure there falls back, but a stop does not start the slow way.
        Assert.Matches(@"return BatchDecoder\.Read\([^;]*stop\); \}\s+catch \(Exception ex\) when \(ex is not \(System\.OperationCanceledException or RecordingTooLongException\)\)", Sound);
        Assert.Contains("turns.TryTake(out var turn, SilentMs, stop)", Source.Read(Android + "BatchDecoder.cs"));
        var phone = new FakeNotePhone();
        var decoder = new Decoder();
        var seen = new List<string>();
        using var note = new VoiceNoteViewModel(phone, decoder.Decode);
        note.Changed += s => seen.Add(s.Status);
        phone.Until(() => note.State.Status == "Opening… 40%");
        decoder.Finish.Set();
        phone.Until(() => note.State.Status == "Done");
        Assert.Equal(["Opening… 40%", "Transcribing…", "Done"], seen.Distinct());
    }

    [Fact] // Issue 7
    public void ATextThatIsNotCompleteSaysSo()
    {
        using var hold = new ManualResetEventSlim();
        int heard = 0;
        var phone = new CountingPhone(() => { if (Interlocked.Increment(ref heard) == 2) hold.Wait(5000); });
        using var note = new VoiceNoteViewModel(phone, () => new float[3 * AudioTools.Rate]);
        phone.Until(() => note.State.Text.Length > 0);
        Assert.False(note.State.Complete);
        hold.Set();
        phone.Until(() => note.State.Status == "Done");
        Assert.True(note.State.Complete);
        Assert.Contains("CopyText(_note?.State.Text, _note?.State.Complete != false)", Notes);
        Assert.Contains("complete ? \"Text Copied\" : \"Copied so far\"", Source.Read(Android + "DictationService.cs"));
    }

    [Fact] // Issue 10
    public void ANewerRecordingEndsTheSearch()
    {
        Assert.Matches(@"ForgetSearch\(\);\s+CloseCard\(\);\s+CloseNote\(\);", Notes);
        Assert.Matches(@"Waiting\.Begin\(\);\s+DictationService\.Current\?\.ForgetSearch\(\);", Share);
    }

    [Fact] // Issue 11: checked on the phone with a made-up app that streams.
    public void AStreamIsKeptInMemoryBeforeItIsRead() =>
        Assert.Matches(@"StatSize: < 0 \} stream\)[\s\S]*StreamedSound\.Keep\(stream, stop\)[\s\S]*RecordingKey\.Of", Share);

    [Fact] // Issue 12
    public void BackEndsOnlyTheShareThatIsOpening()
    {
        var dropped = new List<string>();
        var waiting = new SharedRecordings<string>(dropped.Add);
        waiting.Arrived(waiting.Begin(), "older", 0);
        int slow = waiting.Begin();
        waiting.Cancel(slow);
        Assert.False(waiting.Arrived(slow, "slow", 0));
        Assert.Equal(["slow"], dropped);
        Assert.Equal("older", waiting.Take(0));
        // Nothing was lost by a lock afterwards.
        waiting.Lock();
        Assert.False(waiting.TakeLost());
        // An old one that is given up does not touch a newer one.
        int old = waiting.Begin(), newer = waiting.Begin();
        waiting.Cancel(old);
        Assert.True(waiting.Arrived(newer, "newer", 0));
        Assert.Contains("DictationService.Waiting.Cancel(number);", Share);
        Assert.Contains("PostDelayed(ShowOpening, OpeningDelayMs)", Share);
    }
}
