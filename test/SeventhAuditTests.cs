using OfflineDictation.Core;

namespace OfflineDictation.Tests.Regression;

/// <summary>The bugs of the seventh audit (2026-12-30): words lost on Close, retries, early Insert, dragging. The numbers are those of that list.</summary>
public class SeventhAuditTests
{
    private const string Android = "OfflineDictation.Android/";
    private static readonly string Service = Source.Read(Android + "DictationService.cs");

    /// <summary>A phone whose model hears a word at once but shows it only at the end, and the memory for Undo in the next box.</summary>
    private static (FakeDictationPhone Phone, ClearedText Kept) Late() =>
        (new FakeDictationPhone { Model = () => new LateSpeech("first", "second", "third") }, new ClearedText());

    private static DictationViewModel Open(FakeDictationPhone phone, ClearedText kept)
    {
        var box = new DictationViewModel(phone, SpeechLanguage.English, cleared: kept.Read(phone.NowMs));
        kept.Follow(box, () => phone.NowMs);
        return box;
    }

    /// <summary>Gives a late answer that must not come every chance to come.</summary>
    private static void LetTimePass(FakeDictationPhone phone)
    {
        phone.Wait(DictationViewModel.LastSoundMs);
        for (int i = 0; i < 10; i++)
        {
            Thread.Sleep(10);
            phone.RunPosted();
        }
    }

    [Fact] // Issue 1
    public void WordsNotYetOnTheScreenComeBackWithUndo()
    {
        var (phone, kept) = Late();
        var box = Open(phone, kept);
        bool closed = false;
        box.Closed += () => closed = true;
        phone.Speak([0]);
        Assert.Equal("", box.State.Text);
        box.Close();
        Assert.True(closed);
        Assert.Equal(0, phone.Mics);
        // The last piece of sound comes after the microphone was stopped.
        phone.Speak([1]);
        phone.Until(() => kept.Read(phone.NowMs) != "");
        Assert.Equal(0, phone.Mics);

        using var next = Open(phone, kept);
        Assert.Equal(("", true), (next.State.Text, next.State.CanUndo));
        next.Undo();
        phone.Until(() => next.State.Text == "First second");
        // Never on the disk: the user closed the box.
        Assert.DoesNotContain(phone.Kept, text => text.Contains("irst"));
    }

    [Fact] // Issue 1: the model was still loading.
    public void WordsAreKeptWhenTheModelComesOnlyAfterClose()
    {
        var (phone, kept) = Late();
        using var loaded = new ManualResetEventSlim();
        phone.Model = () =>
        {
            loaded.Wait();
            return new LateSpeech("first");
        };
        var box = Open(phone, kept);
        phone.Speak([0]);
        box.Close();
        LetTimePass(phone);
        Assert.Equal("", kept.Read(phone.NowMs));
        loaded.Set();
        phone.Until(() => kept.Read(phone.NowMs) == "First");
    }

    [Fact]
    public void ASilentBoxClosesWithOneTapAndLeavesNothing()
    {
        var (phone, kept) = Late();
        var box = Open(phone, kept);
        bool closed = false;
        box.Closed += () => closed = true;
        box.Close();
        Assert.True(closed);
        LetTimePass(phone);
        Assert.Equal("", kept.Read(phone.NowMs));
    }

    [Fact]
    public void ADiscardStaysFinalAlsoForWordsThatWereStillComing()
    {
        var (phone, kept) = Late();
        var box = Open(phone, kept);
        phone.Speak([0]);
        phone.Speak([1]);
        phone.Until(() => box.State.Text == "First");
        box.Close();
        phone.NowMs += DictationViewModel.DoubleTapMs;
        box.Close();
        LetTimePass(phone);
        Assert.Equal("", kept.Read(phone.NowMs));
    }

    [Fact]
    public void ALockEndsTheWaitForLateWords()
    {
        var (phone, kept) = Late();
        var box = Open(phone, kept);
        phone.Speak([0]);
        box.Close();
        kept.Forget();
        LetTimePass(phone);
        Assert.Equal(("", 0), (kept.Read(phone.NowMs), phone.Mics));
        Assert.Contains("_cleared.Forget();", Source.Read(Android + "DictationService.Lock.cs"));
    }

    [Fact]
    public void LateWordsNeverTouchTheTextOfANewerBox()
    {
        var (phone, kept) = Late();
        var old = Open(phone, kept);
        phone.Speak([0]);
        old.Close();
        phone.Model = () => new FakeSpeech("first", "second", "third");
        using var next = Open(phone, kept);
        phone.Speak([1]);
        phone.Until(() => next.State.Text == "Second");
        phone.Until(() => next.State.CanUndo);
        phone.Speak([2]);
        // The word being said goes on as one piece, and the older words wait for Undo.
        phone.Until(() => next.State.Text == "Second third");
        // What was cleared in this box itself is newer, so it comes back first.
        next.Clear();
        phone.Until(() => next.State.Text == "");
        next.Undo();
        phone.Until(() => next.State.Text == "Second third");
        Assert.True(next.State.CanUndo);
        next.Undo();
        phone.Until(() => next.State.Text == "First second third");
        phone.Until(() => !next.State.CanUndo);
    }

    [Fact]
    public void ANewerBoxThatClosesEndsTheOlderWait()
    {
        var (phone, kept) = Late();
        var old = Open(phone, kept);
        phone.Speak([0]);
        old.Close();
        var next = Open(phone, kept);
        next.Dispose();
        LetTimePass(phone);
        Assert.Equal("", kept.Read(phone.NowMs));
    }

    [Fact]
    public void LateWordsComeBehindTheTextClearedBeforeThem()
    {
        var (phone, kept) = Late();
        phone.Model = () => new FakeSpeech("first", "second");
        var box = Open(phone, kept);
        phone.Speak([0]);
        phone.Until(() => box.State.Text == "First");
        box.Clear();
        phone.Until(() => box.State is { Text: "", CanUndo: true });
        phone.Speak([1]);
        box.Close();
        Assert.Equal("First", kept.Read(phone.NowMs));
        phone.Until(() => kept.Read(phone.NowMs) == "First Second");
    }

    [Theory] // Issue 2
    [InlineData("\n", " "), InlineData("\n", ""), InlineData("\n", "\n\n"), InlineData(" ", "\u00A0")]
    public void AFieldThatChangesSpacesIsNotWrittenTwice(string from, string to)
    {
        const string said = "one two\nthree";
        var fields = new FakeFields { Front = 1, Changes = text => text.Replace(from, to) };
        fields.Texts[1] = "Hi one two";
        var tries = new InsertTries();
        InsertResult Write()
        {
            var result = InsertResult.Empty;
            fields.Write(new InsertRequest(said, false, tries, default), r => result = r);
            return result;
        }
        string expected = "Hi one two" + (" " + said).Replace(from, to);

        // Seen at once.
        Assert.Equal(InsertResult.Arrived, Write());
        Assert.Equal(expected, fields.Texts[1]);

        // Not seen at first, and found by the second tap.
        (fields.Texts[1], fields.Seen, tries) = ("Hi one two", false, new InsertTries());
        Assert.Equal(InsertResult.NotConfirmed, Write());
        fields.Seen = true;
        Assert.Equal(InsertResult.Arrived, Write());
        Assert.Equal(expected, fields.Texts[1]);

        // An old copy is still not taken for a new one.
        (fields.Lands, tries) = (false, new InsertTries());
        Assert.Equal(InsertResult.NotConfirmed, Write());
    }

    [Theory] // Issue 3
    [InlineData("Good morning my friend see you tomorrow it's late", "Good morning my friend.", "See you tomorrow.", "It’s late.")]
    [InlineData("Good morning. See you tomorrow", "Good morning.", "Period.", "See you tomorrow.")]
    [InlineData("Good morning\nSee you tomorrow", "Good morning.", "New line.", "See you tomorrow.")]
    [InlineData("Thank you see John New York Will", "Thank you. See John.", "New York.", "Will.")]
    public void OnlyASpokenPeriodOrLineMakesACapital(string expected, params string[] pieces)
    {
        var draft = new Draft();
        foreach (string piece in pieces)
        {
            draft.SetPartial(piece);
            string partial = draft.Render();
            draft.Commit(piece);
            // The word must not change its first letter when the piece ends.
            Assert.Equal(partial, draft.Render());
        }
        Assert.Equal(expected.Replace("it's", "it’s"), draft.Render());
    }

    [Fact] // Issue 4
    public void AnEarlyInsertWaitsForTheWord()
    {
        var phone = new FakeDictationPhone { Model = () => new LateSpeech("first") };
        var sent = new List<string>();
        phone.Write = (request, done) => { sent.Add(request.Text); done(InsertResult.Arrived); };
        var box = new DictationViewModel(phone, SpeechLanguage.English);
        bool closed = false;
        box.Closed += () => closed = true;
        phone.Speak([0]);
        Assert.Equal(("", true), (box.State.Text, box.State.CanInsert));
        box.Insert();
        Assert.Equal(("Inserting…", false, 0), (box.State.Status, box.State.CanInsert, phone.Mics));
        phone.Until(() => closed);
        Assert.Equal(["First"], sent);
    }

    [Fact] // Issue 4
    public void AnEarlyInsertWithoutWordsListensAgain()
    {
        var phone = new FakeDictationPhone();
        using var box = new DictationViewModel(phone, SpeechLanguage.English);
        box.AppInFront("chat");
        box.Insert();
        phone.Until(() => box.State.CanInsert);
        Assert.Equal(("Nothing to insert yet", true, 1, false), (box.State.Status, box.State.Listening, phone.Mics, box.State.CanCopy));
        phone.Speak([0]);
        phone.Until(() => box.State is { Text: "First", Status: "Listening" });
        // It still knows which app it belongs to.
        box.AppInFront("other");
        Assert.Equal(0, phone.Mics);
    }

    [Theory] // Issue 4: the microphone must not come back on by itself then.
    [InlineData("lock"), InlineData("leave"), InlineData("close")]
    public void NothingRecordsAfterALockOrLeavingDuringAnEarlyInsert(string how)
    {
        var phone = new FakeDictationPhone();
        using var box = new DictationViewModel(phone, SpeechLanguage.English);
        box.AppInFront("chat");
        box.Insert();
        Assert.True(box.NeedsFront);
        if (how == "lock") box.Lock();
        else if (how == "leave") box.AppInFront("other");
        else box.Close();
        LetTimePass(phone);
        Assert.Equal((0, false), (phone.Mics, box.State.Listening));
    }

    [Fact] // Issues 5 and 4: moving the bubble is a window change, which put it back in the middle of a drag.
    public void TheBubbleStaysUnderTheFinger()
    {
        Assert.Matches(@"if \(_bubble\.Dragging\) return;\s+if \(_bubbleAt is", Service);
        Assert.Contains("if (_bubble != button || _bubbleAt is not { } at) return;", Service);
        Assert.Contains("public bool Dragging => _dragging;", Source.Read(Android + "PressButton.cs"));
        Assert.Contains("if (_dictation is not { NeedsFront: true } dictation) return;", Service);
    }

    [Fact] // Issue 6
    public void AnotherDisplaySizeDrawsTheBoxAgain() => Assert.Matches(@"string Appearance => .*DensityDpi\} \{Room\}", Service);

    [Theory] // Issue 7: the spare box is drawn before the tap, so its first look must be the real one.
    [InlineData(SpeechLanguage.Hebrew), InlineData(SpeechLanguage.English)]
    public void TheSpareBoxLooksLikeANewBox(SpeechLanguage language)
    {
        using var box = new DictationViewModel(new FakeDictationPhone(), language);
        Assert.Equal(DictationViewModel.Opening(language), box.State);
        Assert.Contains("ShowState(next, DictationViewModel.Opening(LastLanguage()));", Service);
        // A hidden box must not keep the screen on.
        string draw = Service[Service.IndexOf("private void ShowState(", StringComparison.Ordinal)..Service.IndexOf("private void ShowMicrophone(", StringComparison.Ordinal)];
        Assert.DoesNotContain("KeepScreenOn", draw);
    }

    [Theory] // Issue 8
    [InlineData("", "\n"), InlineData("Hi", "Hi\n"), InlineData("Hi\n", "Hi\n\n"), InlineData("a\nb\nc\n", "a\nb\nc\n\n")]
    public void ALineBreakAloneIsInserted(string there, string expected)
    {
        var field = new TargetField("chat", 7, 1, 1);
        Assert.Equal(InsertDecision.Insert, InsertRules.Decide(field, field, "\n"));
        var fields = new FakeFields { Front = 1 };
        fields.Texts[1] = there;
        var phone = new FakeDictationPhone { Write = fields.Write, Model = () => new FakeSpeech("newline") };
        var box = phone.Said("\n");
        bool closed = false;
        box.Closed += () => closed = true;
        box.Insert();
        phone.Until(() => closed);
        Assert.Equal(expected, fields.Texts[1]);
    }

    [Fact] // Issue 8
    public void ALineBreakThatDidNotArriveIsNotCalledInserted()
    {
        string many = string.Concat(Enumerable.Repeat("word\n", 200));
        Assert.False(InsertRules.Arrived(new(many, ""), new(many[^101..], ""), "\n"));
        Assert.True(InsertRules.Arrived(new(many, ""), new((many + "\n")[^101..], ""), "\n"));
        Assert.True(InsertRules.Arrived(new("Hi", ""), new("Hi ", ""), "\n"));
        Assert.False(InsertRules.Arrived(null, new("Hi\n", ""), "\n"));
    }

    [Fact] // Issue 9
    public void TheTestFieldKeepsItsName()
    {
        string setup = Source.Read(Android + "MainActivity.cs");
        Assert.Contains("name.LabelFor = 1001;", setup);
        Assert.DoesNotContain("Hint = ", setup);
    }
}
