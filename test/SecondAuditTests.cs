using System.Text.RegularExpressions;
using OfflineDictation.Core;

namespace OfflineDictation.Tests.Regression;

/// <summary>The bugs of the second UI audit (2026-12-30). The numbers are those of that list.</summary>
public class SecondAuditTests
{
    private const string Android = "OfflineDictation.Android/";
    private static readonly string Service = Source.Read(Android + "DictationService.cs"), Notes = Source.Read(Android + "DictationService.VoiceNotes.cs"),
        Setup = Source.Read(Android + "MainActivity.cs");

    private static string Part(string source, string from, string to)
    {
        int start = source.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, "not found: " + from);
        return source[start..source.IndexOf(to, start, StringComparison.Ordinal)];
    }

    private sealed class BrokenStream : MemoryStream
    {
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException();
        public override int Read(Span<byte> buffer) => throw new IOException();
    }

    [Fact] // Issue 1: both got an empty key, so the second recording showed the text of the first.
    public void RecordingsThatCannotBeCheckedNeverShareAKey()
    {
        string cannotOpen = RecordingKey.Of(5, () => throw new IOException()), cannotRead = RecordingKey.Of(5, () => new BrokenStream()), again = RecordingKey.Of(5, () => new BrokenStream());
        Assert.Equal(3, new HashSet<string> { cannotOpen, cannotRead, again }.Count);
        Assert.DoesNotContain("", new[] { cannotOpen, cannotRead, again });
        Assert.Matches(@"CloseFile\(file\);\s+file = null;", Source.Read(Android + "ShareActivity.cs"));
    }

    [Fact] // Issue 2: the second half of a double tap answered a question nobody had read.
    public void ADoubleTapOnCloseKeepsTheText()
    {
        var phone = new FakeDictationPhone();
        using var box = phone.Said();
        bool closed = false;
        box.Closed += () => closed = true;
        box.Close();
        phone.NowMs += 100;
        box.Close();
        Assert.Equal((false, "First", BoxAction.Close), (closed, box.State.Text, box.State.Confirming));
        phone.NowMs += DictationViewModel.DoubleTapMs;
        box.Close();
        Assert.True(closed);
    }

    [Fact]
    public void ADoubleTapOnInsertDoesNotWriteInAnotherField()
    {
        var phone = new FakeDictationPhone { Result = InsertResult.OtherField };
        using var box = phone.Said();
        bool closed = false;
        box.Closed += () => closed = true;
        box.Insert();
        phone.Until(() => box.State.Confirming == BoxAction.Insert);
        phone.Result = InsertResult.Arrived;
        phone.NowMs += 100;
        box.Insert();
        Assert.Equal((false, BoxAction.Insert, true), (closed, box.State.Confirming, box.State.CanInsert));
        phone.NowMs += DictationViewModel.DoubleTapMs;
        box.Insert();
        phone.Until(() => closed);
    }

    /// <summary>Splits a packet the way a decoder does (RFC 6716, 3.2). Only for one frame, or for frames that each have their own length.</summary>
    private static List<byte[]> Frames(byte[] packet)
    {
        if ((packet[0] & 3) == 0) return [packet[1..]];
        Assert.Equal((3, 0x80), (packet[0] & 3, packet[1] & 0xC0));
        int count = packet[1] & 63, at = 2;
        var lengths = new List<int>();
        for (int i = 0; i < count - 1; i++)
        {
            int length = packet[at++];
            if (length >= 252) length += 4 * packet[at++];
            lengths.Add(length);
        }
        lengths.Add(packet.Length - at - lengths.Sum());
        var frames = new List<byte[]>();
        foreach (int length in lengths)
        {
            frames.Add(packet[at..(at + length)]);
            at += length;
        }
        return frames;
    }

    [Fact] // Issue 3: the phone's decoder needs 3 ms per packet, so a note of 93 s showed nothing for 16 s.
    public void JoinedPacketsHoldTheSameFrames()
    {
        const byte twenty = 9 << 3;
        byte[][] sent = [.. new[] { 0, 1, 251, 252, 700, 1275 }.Select((length, i) => (byte[])[twenty, .. Enumerable.Repeat((byte)(i + 1), length)])];
        var group = new List<byte[]> { sent[0] };
        foreach (byte[] next in sent[1..])
        {
            Assert.True(OpusPackets.Fits(group, next, 8192));
            group.Add(next);
        }
        Assert.Equal(sent.Select(p => p[1..]), Frames(OpusPackets.Join(group)));
        // 120 ms is the most that one packet may hold.
        Assert.False(OpusPackets.Fits(group, sent[1], 8192));
        Assert.Same(sent[4], OpusPackets.Join([sent[4]]));
    }

    [Fact]
    public void OnlyPacketsOfOneKindThatFitAreJoined()
    {
        byte[] twenty = [9 << 3, 1, 2], sixty = [11 << 3, 1, 2], two = [9 << 3 | 1, 1, 2];
        Assert.False(OpusPackets.Fits([twenty], sixty, 8192));
        Assert.False(OpusPackets.Fits([twenty], two, 8192));
        Assert.False(OpusPackets.Fits([two], two, 8192));
        Assert.True(OpusPackets.Fits([sixty], sixty, 8192));
        Assert.False(OpusPackets.Fits([sixty, sixty], sixty, 8192));
        Assert.True(OpusPackets.Fits([twenty], twenty, 10));
        Assert.True(OpusPackets.Join([twenty, twenty]).Length <= 10);
        Assert.False(OpusPackets.Fits([twenty], twenty, 9));
        Assert.Contains("opus.Read(room, out time)", Source.Read(Android + "SoundFile.cs"));
    }

    [Fact] // Issue 4
    public void WhatTheKeyboardSelectedHasARing()
    {
        Assert.Matches(@"StateFocused\], Face\(.*\.Ink, Look\.FocusDp\)", Source.Read(Android + "PressButton.cs"));
        Assert.Contains("focused.SetStroke(Dp(Look.FocusDp), _look.Ink);", Setup);
        Assert.Contains(": FocusCard() }", Setup);
    }

    [Fact] // Issue 5
    public void AChangedSwitchDoesNotRebuildItsLine()
    {
        Assert.Matches(@"if \(sameLines\)\s+foreach \(var option in now\.Options\) _switches", Setup);
        Assert.Single(Regex.Matches(Setup, @"_options!\.RemoveAllViews"));
    }

    [Fact] // Issue 6
    public void ARecordingThatWaitedTooLongIsReportedOnce()
    {
        var waiting = new SharedRecordings<string>(_ => { });
        waiting.Arrived(waiting.Begin(), "a", 0);
        Assert.False(waiting.TakeExpired());
        Assert.Null(waiting.Take(SharedRecordings<string>.LongestWaitMs + 1));
        Assert.True(waiting.TakeExpired());
        Assert.False(waiting.TakeExpired());
        Assert.False(waiting.TakeLost());
        Assert.Contains("else if (Waiting.TakeExpired()) Say(", Notes);
    }

    private sealed class FailingPhone(bool quick) : FakeScreen, IVoiceNotePlatform
    {
        public SpeechLanguage DetectLanguage(float[] samples) => SpeechLanguage.Hebrew;
        public IStreamingRecognizer OpenModel(SpeechLanguage language) => quick ? new FakeSpeech("quick") : throw new IOException();
        public bool HasAccurateModel(SpeechLanguage language) => true;
        public IAccurateModel OpenAccurateModel(CancellationToken stop) => throw new IOException();
    }

    [Theory] // Issue 7
    [InlineData(true, "quick", "Could not improve. The quick text is complete")]
    [InlineData(false, "", "This recording could not be read")]
    public void AFailureSaysWhatIsMissing(bool quick, string text, string status)
    {
        var phone = new FailingPhone(quick);
        using var note = new VoiceNoteViewModel(phone, () => new float[AudioTools.Rate]);
        phone.Until(() => note.State.CanRetry);
        Assert.Equal((text, status), (note.State.Text, note.State.Status));
    }

    [Fact] // Issue 8
    public void TheLastWordsDoNotHideWhyTheMicrophoneIsOff()
    {
        var phone = new FakeDictationPhone();
        using var box = phone.Said();
        phone.Problem(MicProblem.Failed);
        phone.Until(() => !box.State.Listening);
        phone.Speak([1]);
        phone.Until(() => box.State.Text == "First second");
        Assert.Equal("Microphone stopped. Tap Resume", box.State.Status);
        box.Clear();
        phone.Until(() => box.State.Text == "");
        Assert.Equal("Paused", box.State.Status);
    }

    [Fact] // Issue 9: a box that was put aside hid the icons, and a share spoke of a box that nobody could see.
    public void ABoxThatWasPutAsideHidesNoIconsAndIsNamed()
    {
        Assert.Contains("NotesCovered => _box != null && !_folded || _card != null || _opening;", Notes);
        Assert.Contains("Say(Words.Get(_folded ? \"Finish your text first. Tap the blue bubble\" : \"It opens when you close this box\"));", Notes);
        Assert.Matches(@"if \(_folded\)\s+\{\s+Say\(Words\.Get\(""Finish your text first", Part(Notes, "void TapMark(", "#if TEST_AUDIO"));
        Assert.Contains("Words.Get(_folded ? \"Back to your text\" : \"Start dictation\")", Service);
    }

    [Fact] // Issue 10
    public void OpeningTheBoxEndsASearch()
    {
        string open = Part(Service, "private void OpenBox()", "new DictationViewModel(");
        Assert.True(open.IndexOf("ForgetSearch();", StringComparison.Ordinal) is > 0 and var at && at < open.IndexOf("AlertFirst()", StringComparison.Ordinal));
    }

    [Fact] // Issue 11
    public void TheDayIsKeptWhileTheNotesStayInPlace()
    {
        var day = new DateOnly(2026, 12, 28);
        var days = new NoteDays<int>();
        days.Seen([10, 20], [day, null]);
        days.Seen([10, 20], [null, null]);
        Assert.Equal((day, null, null), (days[0], days[1], days[2]));
        Assert.False(days.At([10, 21]));
        days.Seen([10, 21], [null, null]);
        Assert.Null(days[0]);
        days.Seen([10, 21], [day, day]);
        days.Forget();
        days.Seen([10, 21], [null, null]);
        Assert.Null(days[0]);
        // Hiding the icons for a box of ours does not touch the days; a scroll under it, or a lock, does.
        Assert.DoesNotContain("_days", Part(Notes, "private void ShowMarks(", "private void TapMark("));
        Assert.Contains("if (NotesCovered) _days.Forget();", Notes);
        Assert.Contains("_days.Forget();", Source.Read(Android + "DictationService.Lock.cs"));
        Assert.Contains("e.PackageName != PackageName) NotesEvent", Service);
    }

    [Fact] // Issue 12
    public void TheAlertStartsTheFix()
    {
        string guard = Source.Read(Android + "Guard.cs");
        Assert.Contains("if (!steps) screen.PutExtra(MainActivity.FixNow, true);", guard);
        Assert.Contains("PendingIntentFlags.UpdateCurrent", guard);
    }

    [Theory] // Issue 13
    [InlineData("It works.", "It works. First")]
    [InlineData("It works?", "It works? First")]
    [InlineData("It works\n", "It works\nFirst")]
    [InlineData("It works,", "It works, first")]
    [InlineData("It works", "It works first")]
    public void ASentenceAfterRecoveredTextStartsWithACapital(string before, string expected)
    {
        var d = new Draft();
        d.Restore(before);
        d.Commit("first");
        Assert.Equal(expected, d.Render());
    }

    [Fact] // Issue 14
    public void LeavingTheAppSaysWhyItPaused()
    {
        var phone = new FakeDictationPhone();
        using var box = phone.Said();
        box.AppInFront("chat");
        box.AppInFront("launcher");
        Assert.Equal("Paused, you left the app. Tap Resume", box.State.Status);
        box.TogglePause();
        box.TogglePause();
        Assert.Equal("Paused", box.State.Status);
    }

    [Fact] // Issue 15
    public void TheLogNeverHoldsTheDayOfARecording()
    {
        Assert.Contains("slow button {log ?? text}", Service);
        Assert.Matches(@"OpenSaved\(saved, note\);\s+\}, textSize: 18, log: ""day""\)", Notes);
    }

    [Fact] // Issue 16
    public void TheNativeLibraryIsListedOnceAndWarningsStopTheBuild()
    {
        string project = Source.Read(Android + "OfflineDictation.Android.csproj");
        Assert.DoesNotContain("<AndroidNativeLibrary Include", project);
        Assert.Contains("<MSBuildTreatWarningsAsErrors>true</MSBuildTreatWarningsAsErrors>", project);
    }
}
