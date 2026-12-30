using OfflineDictation.Core;

namespace OfflineDictation.Tests.Regression;

/// <summary>The bugs of the third UI audit (2026-12-30): drafts, retries, late answers. The numbers are those of that list.</summary>
public class ThirdAuditTests
{
    private const string Android = "OfflineDictation.Android/";
    private static readonly string Service = Source.Read(Android + "DictationService.cs");

    /// <summary>A box that heard "First", and the fields it can write in.</summary>
    private static (FakeDictationPhone Phone, FakeFields Fields, DictationViewModel Box) Writing(params (int Node, string Text)[] texts)
    {
        var fields = new FakeFields();
        foreach (var (node, text) in texts) fields.Texts[node] = text;
        fields.Front = texts[0].Node;
        var phone = new FakeDictationPhone { Write = fields.Write };
        return (phone, fields, phone.Said());
    }

    private static void InsertUnconfirmed(FakeDictationPhone phone, DictationViewModel box)
    {
        box.Insert();
        phone.Until(() => box.State.CanInsert);
        Assert.Equal("Check the field. The text may be there", box.State.Status);
    }

    [Theory] // Issue 1: the other field had the same words, so nothing was written and the draft was deleted.
    [InlineData(2, "First ok", "First ok First")]
    [InlineData(2, "Firstly", "Firstly First")]
    [InlineData(0, "First", "First First")]
    public void ARetryInAnotherFieldIsAlwaysWritten(int other, string there, string expected)
    {
        var (phone, fields, box) = Writing((1, ""), (other, there));
        bool closed = false;
        box.Closed += () => closed = true;
        fields.Seen = false;
        InsertUnconfirmed(phone, box);
        (fields.Front, fields.Seen) = (other, true);
        box.Insert();
        phone.Until(() => closed);
        Assert.Equal(("First", expected), (fields.Texts[1], fields.Texts[other]));
    }

    [Theory] // Each field remembers its own tries, also after another field was tried.
    [InlineData(false), InlineData(true)]
    public void ARetryInTheSameFieldWritesNothingTwice(bool otherBetween)
    {
        var (phone, fields, box) = Writing((1, "Hi"), (2, ""));
        bool closed = false;
        box.Closed += () => closed = true;
        fields.Seen = false;
        InsertUnconfirmed(phone, box);
        if (otherBetween)
        {
            fields.Front = 2;
            InsertUnconfirmed(phone, box);
            fields.Front = 1;
        }
        fields.Seen = true;
        box.Insert();
        phone.Until(() => closed);
        Assert.Equal(("Hi First", otherBetween ? "First" : ""), (fields.Texts[1], fields.Texts[2]));
    }

    [Theory] // Issue 5: the third try had forgotten the part that arrived first.
    [InlineData(false, 1), InlineData(false, 3), InlineData(true, 1)]
    public void ManyTriesWriteEveryPartOnce(bool secondLands, int more)
    {
        var (phone, fields, box) = Writing((1, ""));
        bool closed = false;
        box.Closed += () => closed = true;
        fields.Seen = false;
        InsertUnconfirmed(phone, box);
        box.TogglePause();
        phone.Speak([1]);
        phone.Until(() => box.State.Text == "First second");
        fields.Lands = secondLands;
        for (int i = 0; i < more; i++) InsertUnconfirmed(phone, box);
        fields.Lands = fields.Seen = true;
        box.Insert();
        phone.Until(() => closed);
        Assert.Equal("First second", fields.Texts[1]);
    }

    [Theory]
    [InlineData(InsertResult.NotConfirmed), InlineData(InsertResult.NoField), InlineData(InsertResult.Password), InlineData(InsertResult.OtherField)]
    public void AnInsertThatFailsKeepsTheText(InsertResult result)
    {
        var phone = new FakeDictationPhone { Result = result };
        using var box = phone.Said();
        phone.Wait(DictationViewModel.KeepMs);
        box.Insert();
        phone.Until(() => box.State.CanInsert);
        Assert.Equal("First", box.State.Text);
        Assert.Equal(["First"], phone.Kept);
        // An error while writing counts as not confirmed.
        Assert.Matches(@"var result = InsertResult\.NotConfirmed;\s+try", Service);
    }

    [Theory] // Issue 2: the last word came only when the model was let go, a minute later.
    [InlineData("pause"), InlineData("leave"), InlineData("lock"), InlineData("failed"), InlineData("quiet")]
    public void TheLastWordComesRightAfterTheMicrophoneStops(string how)
    {
        var phone = new FakeDictationPhone { Model = () => new LateSpeech("first", "second") };
        using var box = new DictationViewModel(phone, SpeechLanguage.English);
        box.AppInFront("chat");
        phone.Speak([0]);
        phone.Speak([1]);
        phone.Until(() => box.State.Text == "First");
        switch (how)
        {
            case "pause": box.TogglePause(); break;
            case "leave": box.AppInFront("launcher"); break;
            case "lock": box.Lock(); break;
            case "failed": phone.Problem(MicProblem.Failed); phone.RunPosted(); break;
            case "quiet": phone.Wait(DictationViewModel.QuietLimitMs + 100); break;
        }
        Assert.False(box.State.Listening);
        string why = box.State.Status;
        phone.Wait(DictationViewModel.LastSoundMs);
        phone.Until(() => box.State.Text == "First second");
        Assert.Equal((why, false), (box.State.Status, box.State.Listening));
    }

    [Fact]
    public void AQuickResumeDoesNotCutTheWord()
    {
        var phone = new FakeDictationPhone { Model = () => new LateSpeech("first", "second", "third") };
        using var box = new DictationViewModel(phone, SpeechLanguage.English);
        phone.Speak([0]);
        phone.Speak([1]);
        phone.Until(() => box.State.Text == "First");
        box.TogglePause();
        box.TogglePause();
        phone.Wait(DictationViewModel.LastSoundMs);
        phone.Speak([2]);
        // A cut would show "third" only later, and "second" at once.
        phone.Until(() => box.State.Text != "First");
        Assert.Equal("First second", box.State.Text);
        Assert.True(box.State.Listening);
    }

    [Fact] // Issue 3: a save that failed halfway left an empty file.
    public void AFailedSaveLeavesTheOlderText()
    {
        string folder = Directory.CreateTempSubdirectory("kept").FullName, path = Path.Combine(folder, "unfinished.txt");
        try
        {
            KeptText.Save(path, "old שלום");
            KeptText.Save(path, "older");
            Assert.Equal("older", File.ReadAllText(path));
            // Nothing can be written where the new copy goes.
            Directory.CreateDirectory(path + ".tmp");
            Assert.ThrowsAny<Exception>(() => KeptText.Save(path, "new"));
            Assert.Equal("older", File.ReadAllText(path));
            Directory.Delete(path + ".tmp");
            // A copy that was cut off by a kill is not read, and does not stop the next save.
            File.WriteAllText(path + ".tmp", "ne");
            Assert.Equal("older", File.ReadAllText(path));
            KeptText.Save(path, "new שלום");
            Assert.Equal("new שלום", File.ReadAllText(path));
            File.WriteAllText(path + ".tmp", "ne");
            KeptText.Save(path, "");
            Assert.Empty(Directory.GetFiles(folder));
        }
        finally { Directory.Delete(folder, true); }
        Assert.Contains("KeptText.Save(KeptFile, text)", Service);
        Assert.Contains("IOException or UnauthorizedAccessException", Service);
    }

    [Fact] // Issue 4: a discarded text was still written, even into the box opened next.
    public void ADiscardedTextIsNotWrittenAndItsLateAnswerTouchesNoNewBox()
    {
        var (phone, fields, box) = Writing((1, ""));
        InsertRequest? asked = null;
        Action<InsertResult>? answer = null;
        phone.Write = (request, done) => (asked, answer) = (request, done);
        var oldProblem = phone.Problem;
        box.Insert();
        phone.Until(() => asked != null);
        Assert.Equal("Inserting…", box.State.Status);
        box.Close();
        Assert.Equal("This deletes the text", box.State.Status);
        phone.NowMs += DictationViewModel.DoubleTapMs;
        box.Close();
        Assert.True(asked!.Stop.IsCancellationRequested);

        phone.Write = fields.Write;
        using var next = phone.Said();
        bool nextClosed = false;
        next.Closed += () => nextClosed = true;
        fields.Write(asked, answer!);
        answer!(InsertResult.Arrived);
        oldProblem(MicProblem.Failed);
        phone.RunPosted();
        Assert.Equal(("", false, "First", true), (fields.Texts[1], nextClosed, next.State.Text, next.State.Listening));
        next.Insert();
        phone.Until(() => nextClosed);
        Assert.Equal("First", fields.Texts[1]);
    }

    [Fact] // The other app can take long to answer: the box may be closed in that time.
    public void DiscardWhileTheFieldIsReadStopsTheWriting()
    {
        using var stop = new CancellationTokenSource();
        var fields = new FakeFields { Front = 1, Texts = { [1] = "" }, BeforeRead = stop.Cancel };
        var result = InsertResult.Arrived;
        fields.Write(new InsertRequest("First", false, new InsertTries(), stop.Token), r => result = r);
        Assert.Equal(("", InsertResult.NoField), (fields.Texts[1], result));
        Assert.Contains("if (request.Stop.IsCancellationRequested || _locked)", Service);
    }

    [Fact] // Issue 6: the next piece of sound, 100 ms later, took the warning away.
    public void TheWarningAboutMissedWordsCanBeRead()
    {
        const string missed = "Some words were missed. Pause a moment";
        var phone = new FakeDictationPhone();
        using var box = phone.Said();
        void Report(MicProblem problem) { phone.Problem(problem); phone.RunPosted(); }
        Report(MicProblem.Busy);
        Report(MicProblem.None);
        phone.Wait(DictationViewModel.ConfirmMs - 100);
        Assert.Equal(missed, box.State.Status);
        // Missed again: the time starts again.
        Report(MicProblem.Busy);
        Report(MicProblem.None);
        phone.Wait(200);
        Assert.Equal(missed, box.State.Status);
        phone.Wait(DictationViewModel.ConfirmMs);
        Assert.Equal("Listening", box.State.Status);
    }

    [Fact] // Issue 7: with a real keyboard the phone hides its own, and the bubble never came.
    public void ARealKeyboardShowsTheBubbleInTextFieldsOnly()
    {
        TargetField text = new("chat", 1, 1), password = new("chat", 1, 0x81), keys = new("game", 1, 0);
        Assert.True(InsertRules.ShowsBubble(false, true, text, false, false));
        Assert.False(InsertRules.ShowsBubble(false, true, password, false, false));
        Assert.False(InsertRules.ShowsBubble(false, true, keys, false, false));
        Assert.False(InsertRules.ShowsBubble(false, true, null, false, false));
        Assert.False(InsertRules.ShowsBubble(false, true, text, true, false));
        // As before without one.
        Assert.False(InsertRules.ShowsBubble(false, false, text, false, false));
        Assert.True(InsertRules.ShowsBubble(true, false, null, false, false));
        Assert.True(InsertRules.ShowsBubble(false, false, null, true, true));
        Assert.False(InsertRules.ShowsBubble(true, true, password, true, true));
        Assert.Contains("InsertRules.ShowsBubble(keyboard != null, RealKeyboard, Field(), _box != null, _folded)", Service);
        Assert.Contains("public override void OnFinishInput()", Service);
    }

    [Fact] // Issue 8
    public void AShareThatFailsWithoutTheBubbleOpensTheSetup() =>
        Assert.Matches(@"Waiting\.Failed\(number\);\s+//[^\n]*\s+if \(DictationService\.Current == null\) OpenSetup\(\);\s+Leave\(", Source.Read(Android + "ShareActivity.cs"));

    [Fact] // Issue 9
    public void ResumeAfterARestSaysThatWordsTakeAMoment()
    {
        const string loading = "Listening. Words appear in a moment…";
        using var loaded = new ManualResetEventSlim(true);
        var phone = new FakeDictationPhone();
        var model = phone.Model;
        phone.Model = () => { loaded.Wait(5000); return model(); };
        using var box = phone.Said();
        phone.Until(() => box.State.Status == "Listening");
        box.Lock();
        phone.Wait(DictationViewModel.LastSoundMs);
        loaded.Reset();
        box.TogglePause();
        phone.Speak([1]);
        phone.Until(() => box.State.Status == loading);
        loaded.Set();
        phone.Until(() => box.State is { Status: "Listening", Text: "First second" });
    }

    [Fact] // Issue 10: the new session knew only the text that was shown.
    public void UndoStillWorksAfterSpeechStopped()
    {
        var phone = new FakeDictationPhone();
        var model = phone.Model;
        using var box = phone.Said();
        box.Clear();
        phone.Until(() => box.State is { Text: "", CanUndo: true });
        phone.Speak([1]);
        phone.Until(() => box.State.Text == "Second");
        phone.Model = () => throw new IOException();
        box.SwitchTo(SpeechLanguage.Hebrew);
        phone.Until(() => box.State.Status == "Speech stopped. Tap Resume");
        phone.Model = model;
        box.TogglePause();
        Assert.Equal(("Second", true), (box.State.Text, box.State.CanUndo));
        box.Undo();
        phone.Until(() => box.State.Text == "First second");
        phone.Speak([2]);
        phone.Until(() => box.State.Text == "First second third");
    }

    [Fact] // Issue 11: the tap did nothing, but the next box opened in that language.
    public void TheLanguageCannotBeChangedWhileInserting()
    {
        var phone = new FakeDictationPhone();
        using var box = phone.Said();
        Action<InsertResult>? answer = null;
        phone.Write = (_, done) => answer = done;
        Assert.True(box.State.CanSwitch);
        box.Insert();
        phone.Until(() => answer != null);
        Assert.False(box.State.CanSwitch);
        Assert.False(box.SwitchTo(SpeechLanguage.Hebrew));
        Assert.Equal(SpeechLanguage.English, box.State.Language);
        answer!(InsertResult.NotConfirmed);
        phone.Until(() => box.State.CanSwitch);
        Assert.True(box.SwitchTo(SpeechLanguage.Hebrew));
        Assert.Matches(@"if \(_dictation\?\.SwitchTo\(language\) != true\) return;\s+_settings!", Service);
        Assert.Contains("hebrew.Enabled = english.Enabled = now.CanSwitch;", Service);
    }

    [Fact] // Issue 12
    public void UndoInTheNextBoxBringsBackWhatWasClearedBeforeClosing()
    {
        var phone = new FakeDictationPhone();
        var kept = new ClearedText();
        var box = phone.Said();
        box.Clear();
        phone.Until(() => box.State is { Text: "", CanUndo: true });
        box.Close();
        kept.Keep(box.Cleared, 0);

        using var next = new DictationViewModel(phone, SpeechLanguage.English, cleared: kept.Read(1000));
        Assert.Equal(("", true), (next.State.Text, next.State.CanUndo));
        next.Undo();
        phone.Until(() => next.State is { Text: "First", CanUndo: false });
        bool closed = false;
        next.Closed += () => closed = true;
        next.Insert();
        phone.Until(() => closed);
        Assert.Equal("", next.Cleared);
    }

    [Fact]
    public void ADiscardedTextIsNotBroughtBack()
    {
        var phone = new FakeDictationPhone();
        var box = phone.Said();
        box.Close();
        phone.NowMs += DictationViewModel.DoubleTapMs;
        box.Close();
        Assert.Equal("", box.Cleared);
    }

    [Fact]
    public void ClearedTextIsForgottenAfterTenMinutesAndByALock()
    {
        var kept = new ClearedText();
        kept.Keep("a", 0);
        // Opening and closing an empty box does not make it last longer.
        kept.Keep("a", 5 * 60_000);
        Assert.Equal("a", kept.Read(ClearedText.LongestMs));
        Assert.Equal("", kept.Read(ClearedText.LongestMs + 1));
        kept.Keep("b", 0);
        kept.Keep("", 1);
        Assert.Equal("", kept.Read(2));
        Assert.Contains("_cleared.Forget();", Source.Read(Android + "DictationService.Lock.cs"));
        Assert.Contains("_cleared.Keep(dictation.Cleared, SystemClock.ElapsedRealtime());", Service);
    }
}
