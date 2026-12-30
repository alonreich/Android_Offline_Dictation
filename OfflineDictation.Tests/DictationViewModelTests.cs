using System.Collections.Concurrent;
using OfflineDictation.Core;

namespace OfflineDictation.Tests;

public class DictationViewModelTests
{
    private sealed class Words(SpeechLanguage language) : IStreamingRecognizer
    {
        private static readonly string[] Hebrew = ["שלום", "פסיק", "מה"], English = ["hello", "comma", "there"];
        public string Text { get; private set; } = "";
        public bool IsEndpoint => false;
        public void Accept(float[] s) => Text += " " + (language == SpeechLanguage.Hebrew ? Hebrew : English)[(int)s[0]];
        public void Reset() => Text = "";
        public string Finish() { string t = Text; Text = ""; return t; }
        public void Dispose() { }
    }

    private sealed class Mic(Action stopped) : IDisposable
    {
        public void Dispose() => stopped();
    }

    private sealed class Phone : IDictationPlatform
    {
        private readonly ConcurrentQueue<Action> _posted = new();
        private readonly List<(long At, Action Run)> _later = [];
        public Func<float[], bool> Speak = _ => false;
        public Action<MicProblem> MicProblem = _ => { };
        public int Mics;
        public bool Broken;
        public List<(string Text, bool AllowOther)> Inserts = [];
        public List<string> Kept = [];
        public List<InsertTries> Tries = [];
        public InsertResult Result = InsertResult.Arrived;
        public long NowMs { get; private set; }

        public IStreamingRecognizer OpenModel(SpeechLanguage language) => Broken ? throw new IOException() : new Words(language);

        public IDisposable StartMic(Func<float[], bool> heard, Action<MicProblem> problem)
        {
            (Speak, MicProblem) = (heard, problem);
            Mics++;
            return new Mic(() => Mics--);
        }

        public void Post(Action action, int delayMs)
        {
            if (delayMs == 0) _posted.Enqueue(action);
            else lock (_later) _later.Add((NowMs + delayMs, action));
        }

        public void Insert(InsertRequest request, Action<InsertResult> done)
        {
            Tries.Add(request.Tries);
            Inserts.Add((request.Text, request.AllowOtherField));
            done(Result);
        }

        public void Keep(string text) => Kept.Add(text);

        public int QuestionMs(int atLeast) => atLeast;

        public void Until(Func<bool> done)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!done())
            {
                Assert.True(clock.ElapsedMilliseconds < 5000, "timed out");
                if (_posted.TryDequeue(out var a)) a();
                else if (LastSound() is { } next)
                {
                    // Time passes on a phone too: the short wait for the last piece of sound comes to its end.
                    NowMs = Math.Max(NowMs, next.At);
                    next.Run();
                }
                else Thread.Sleep(1);
            }

            (long At, Action Run)? LastSound()
            {
                lock (_later)
                {
                    int at = _later.FindIndex(x => x.At <= NowMs + DictationViewModel.LastSoundMs);
                    if (at < 0) return null;
                    var found = _later[at];
                    _later.RemoveAt(at);
                    return found;
                }
            }
        }

        public void Wait(long ms)
        {
            for (long end = NowMs + ms; NowMs < end;)
            {
                NowMs += 100;
                foreach (var x in _later.Where(x => x.At <= NowMs).ToArray()) { _later.Remove(x); x.Run(); }
                while (_posted.TryDequeue(out var a)) a();
            }
        }
    }

    [Fact]
    public void SwitchingLanguageMidSentenceKeepsOrderAndAddsASpace()
    {
        var phone = new Phone();
        using var box = new DictationViewModel(phone, SpeechLanguage.Hebrew);
        phone.Speak([0]);
        box.SwitchTo(SpeechLanguage.English);
        phone.Speak([0]);
        phone.Speak([1]);
        box.SwitchTo(SpeechLanguage.Hebrew);
        phone.Speak([2]);
        phone.Until(() => box.State.Text == "שלום hello, מה");
        Assert.Equal(SpeechLanguage.Hebrew, box.State.Language);
        Assert.True(box.State.Listening);
    }

    [Fact]
    public void PauseStopsTheMicrophoneAtOnceAndKeepsTheText()
    {
        var phone = new Phone();
        using var box = new DictationViewModel(phone, SpeechLanguage.English);
        phone.Speak([0]);
        box.TogglePause();
        Assert.Equal(0, phone.Mics);
        Assert.False(box.State.Listening);
        phone.Until(() => box.State.Text == "Hello");
        box.TogglePause();
        Assert.Equal(1, phone.Mics);
    }

    [Fact]
    public void CloseWithTextNeedsASecondTapWithinThreeSeconds()
    {
        var phone = new Phone();
        bool closed = false;
        using var box = new DictationViewModel(phone, SpeechLanguage.English);
        box.Closed += () => closed = true;
        phone.Speak([0]);
        phone.Until(() => box.State.Text != "");
        box.Close();
        Assert.Equal(BoxAction.Close, box.State.Confirming);
        phone.Wait(DictationViewModel.ConfirmMs + 200);
        Assert.Equal(BoxAction.None, box.State.Confirming);
        box.Close();
        Assert.False(closed);
        phone.Wait(DictationViewModel.DoubleTapMs);
        box.Close();
        Assert.True(closed);
        Assert.Equal(0, phone.Mics);
    }

    [Fact]
    public void EmptyBoxClosesOnFirstTap()
    {
        bool closed = false;
        using var box = new DictationViewModel(new Phone(), SpeechLanguage.English);
        box.Closed += () => closed = true;
        box.Close();
        Assert.True(closed);
    }

    [Fact]
    public void InsertSendsOnceAndCloses()
    {
        var phone = new Phone();
        bool closed = false;
        using var box = new DictationViewModel(phone, SpeechLanguage.English);
        box.Closed += () => closed = true;
        phone.Speak([0]);
        phone.Until(() => box.State.Text == "Hello");
        box.Insert();
        box.Insert();
        phone.Until(() => closed);
        Assert.Equal([("Hello", false)], phone.Inserts);
    }

    [Fact]
    public void OtherFieldIsUsedOnlyAfterASecondTap()
    {
        var phone = new Phone { Result = InsertResult.OtherField };
        bool closed = false;
        using var box = new DictationViewModel(phone, SpeechLanguage.English);
        box.Closed += () => closed = true;
        phone.Speak([0]);
        phone.Until(() => box.State.Text == "Hello");
        box.Insert();
        phone.Until(() => box.State.Confirming == BoxAction.Insert);
        Assert.False(closed);
        phone.Result = InsertResult.Arrived;
        phone.Wait(DictationViewModel.DoubleTapMs);
        box.Insert();
        phone.Until(() => closed);
        Assert.Equal([("Hello", false), ("Hello", true)], phone.Inserts);
    }

    [Fact]
    public void SilenceForAMinutePauses()
    {
        var phone = new Phone();
        using var box = new DictationViewModel(phone, SpeechLanguage.Hebrew);
        phone.Wait(30_000);
        phone.Speak([0]);
        phone.Until(() => box.State.Text != "");
        phone.Wait(45_000);
        Assert.True(box.State.Listening);
        phone.Wait(20_000);
        Assert.False(box.State.Listening);
        Assert.Equal(0, phone.Mics);
    }

    [Fact]
    public void LockingTurnsTheMicrophoneOffKeepsTheTextAndStaysPaused()
    {
        var phone = new Phone();
        using var box = new DictationViewModel(phone, SpeechLanguage.English);
        phone.Speak([0]);
        phone.Until(() => box.State.Text == "Hello");
        box.Lock();
        Assert.Equal(0, phone.Mics);
        phone.Wait(1000);
        Assert.Equal(("Hello", false), (box.State.Text, box.State.Listening));
        box.TogglePause();
        phone.Speak([2]);
        phone.Until(() => box.State.Text == "Hello there");
    }

    [Fact]
    public void EndlessSoundStillStopsAfterTenMinutes()
    {
        var phone = new Phone();
        using var box = new DictationViewModel(phone, SpeechLanguage.English);
        for (int i = 0; i < 19 && box.State.Listening; i++)
        {
            string before = box.State.Text;
            phone.Speak([0]);
            phone.Until(() => box.State.Text != before);
            phone.Wait(30_000);
        }
        Assert.True(box.State.Listening);
        phone.Wait(35_000);
        Assert.False(box.State.Listening);
    }

    [Fact]
    public void TextSurvivesAModelThatCannotLoad()
    {
        var phone = new Phone();
        bool closed = false;
        using var box = new DictationViewModel(phone, SpeechLanguage.Hebrew);
        box.Closed += () => closed = true;
        phone.Speak([0]);
        phone.Until(() => box.State.Text != "");
        phone.Broken = true;
        box.SwitchTo(SpeechLanguage.English);
        phone.Until(() => !box.State.Listening);
        Assert.Contains("stopped", box.State.Status);
        box.Insert();
        phone.Until(() => closed);
        Assert.Equal([("שלום", false)], phone.Inserts);
    }

    private static (Phone, DictationViewModel) Said(string expected = "Hello")
    {
        var phone = new Phone();
        var box = new DictationViewModel(phone, SpeechLanguage.English);
        phone.Speak([0]);
        phone.Until(() => box.State.Text == expected);
        return (phone, box);
    }

    [Fact]
    public void InsertInSilenceWritesNothingAndListensAgain()
    {
        var phone = new Phone();
        using var box = new DictationViewModel(phone, SpeechLanguage.English);
        box.Insert();
        phone.Wait(DictationViewModel.LastSoundMs);
        phone.Until(() => box.State.Listening);
        Assert.Empty(phone.Inserts);
    }

    [Fact]
    public void ClearNeedsOneTapAndUndoBringsTheTextBack()
    {
        var (phone, box) = Said();
        Assert.False(box.State.CanUndo);
        box.Clear();
        phone.Until(() => box.State.Text == "" && box.State.CanUndo);
        box.Undo();
        phone.Until(() => box.State.Text == "Hello" && !box.State.CanUndo);
        box.Dispose();
    }

    [Fact]
    public void PausesSayWhyAndTheLongOneWarnsFirst()
    {
        var phone = new Phone();
        using var quiet = new DictationViewModel(phone, SpeechLanguage.English);
        phone.Wait(DictationViewModel.QuietLimitMs + 1000);
        Assert.Contains("no speech", quiet.State.Status);
        using var box = new DictationViewModel(phone, SpeechLanguage.English);
        bool warned = false;
        for (int i = 0; i < 700 && box.State.Listening; i++)
        {
            if (i % 30 == 0)
            {
                string before = box.State.Text;
                phone.Speak([0]);
                phone.Until(() => box.State.Text != before);
            }
            phone.Wait(1000);
            warned |= box.State.Listening && box.State.Status.Contains("30 seconds");
        }
        Assert.True(warned);
        Assert.Contains("10 minutes", box.State.Status);
    }

    [Fact]
    public void ResumeStartsSpeechAgainAfterAFailureAndKeepsTheText()
    {
        var (phone, box) = Said();
        phone.Broken = true;
        box.SwitchTo(SpeechLanguage.Hebrew);
        phone.Until(() => !box.State.Listening);
        Assert.False(box.State.CanUndo || box.State.CanClear);
        phone.Broken = false;
        box.TogglePause();
        Assert.True(box.State.Listening);
        phone.Speak([0]);
        phone.Until(() => box.State.Text == "Hello שלום");
        box.Dispose();
    }

    [Fact]
    public void AFailedInsertOffersCopyAndTheRetryKnowsWhatWasSent()
    {
        var (phone, box) = Said();
        phone.Result = InsertResult.NotConfirmed;
        Assert.False(box.State.CanCopy);
        box.Insert();
        phone.Until(() => box.State.CanCopy);
        phone.Result = InsertResult.Arrived;
        box.Insert();
        phone.Until(() => phone.Tries.Count == 2);
        Assert.Same(phone.Tries[0], phone.Tries[1]);
    }

    [Fact]
    public void TextIsKeptWhenThePhoneStopsTheAppAndRemovedAfterInsertOrClose()
    {
        var (phone, box) = Said();
        phone.Wait(DictationViewModel.KeepMs + 200);
        Assert.Equal(["Hello"], phone.Kept);
        box.Dispose();
        Assert.Equal(["Hello"], phone.Kept);
        using var next = new DictationViewModel(phone, SpeechLanguage.English, "Hello");
        Assert.Equal("Hello", next.State.Text);
        phone.Speak([2]);
        phone.Until(() => next.State.Text == "Hello there");
        next.Close();
        phone.Wait(DictationViewModel.DoubleTapMs);
        next.Close();
        Assert.Equal("", phone.Kept[^1]);
    }

    [Fact]
    public void LateMessagesFromAnOldMicrophoneAreIgnored()
    {
        var phone = new Phone();
        using var box = new DictationViewModel(phone, SpeechLanguage.Hebrew);
        var old = phone.MicProblem;
        box.TogglePause();
        box.TogglePause();
        old(MicProblem.Failed);
        phone.Wait(100);
        Assert.True(box.State.Listening);
    }
}
