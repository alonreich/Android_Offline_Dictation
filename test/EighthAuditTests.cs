using OfflineDictation.Core;

namespace OfflineDictation.Tests.Regression;

/// <summary>
/// The bugs of the eighth audit (2026-12-30): words lost after a pause, spoken marks, capitals, the line break nobody saw. The numbers are those of that list.
/// The sound is made up here. developer_tools/SpeechCheck reads real speech with the real models.
/// </summary>
public class EighthAuditTests
{
    private const int Chunk = AudioTools.Rate / 10;

    /// <summary>
    /// Behaves like the English model: a word is written late, a piece ends after 1.2 s without new text even when somebody speaks,
    /// and Reset forgets the word that is just being said. Words in Swallowed leave nothing but the model's own mark.
    /// </summary>
    private sealed class SlowModel(params (double Start, double End, string Word)[] said) : ITimedRecognizer
    {
        private const double Late = 0.5;
        private readonly HashSet<string> _swallowed = [];
        private readonly List<TimedText> _pieces = [];
        private double _now, _from, _lastText;
        private IReadOnlyList<TimedText>? _finished;
        public int ReadsAlone;
        public Func<float[], string> Alone = _ => "";

        public SlowModel Swallows(params string[] words) { _swallowed.UnionWith(words); return this; }

        public string Text => string.Concat(_pieces.Select(p => p.Text)).Trim();
        public bool IsEndpoint => _now - _lastText >= 1.2 && _now > 1.2;
        public IReadOnlyList<TimedText> Pieces => _finished ?? _pieces;

        public void Accept(float[] samples)
        {
            _finished = null;
            double before = _now;
            _now += (double)samples.Length / AudioTools.Rate;
            Write(before - Late, _now - Late);
        }

        private void Write(double after, double until)
        {
            foreach (var (start, end, word) in said)
            {
                if (end <= after + 1e-9 || end > until + 1e-9 || start < _from) continue;
                _pieces.Add(new(_swallowed.Contains(word) ? "." : " " + word, start + 0.05));
                if (!_swallowed.Contains(word)) _lastText = _now;
            }
        }

        public void Reset()
        {
            _pieces.Clear();
            // What was said but not written yet is gone.
            (_from, _lastText) = (_now, _now);
        }

        public string Finish()
        {
            Write(_now - Late, double.MaxValue / 2);
            string text = Text;
            _finished = [.. _pieces];
            _pieces.Clear();
            (_now, _from, _lastText) = (0, 1e9, 0);
            return text;
        }

        public string ReadAlone(float[] samples) { ReadsAlone++; return Alone(samples); }
        public void Dispose() { }
    }

    /// <summary>A tone for every word, over the noise of a room.</summary>
    private static float[] Sound(double seconds, double noise, params (double Start, double End, string Word)[] said)
    {
        var random = new Random(1);
        var sound = new float[(int)(seconds * AudioTools.Rate)];
        for (int i = 0; i < sound.Length; i++)
        {
            double at = (double)i / AudioTools.Rate;
            bool voice = said.Any(w => at >= w.Start && at < w.End);
            sound[i] = (float)((voice ? 0.2 * Math.Sin(at * 1300) : 0) + noise * (random.NextDouble() * 2 - 1));
        }
        return sound;
    }

    private static string Dictate(IStreamingRecognizer speech, float[] sound, int chunk = Chunk)
    {
        var draft = new Draft();
        for (int at = 0; at < sound.Length; at += chunk)
        {
            speech.Accept(sound[at..Math.Min(sound.Length, at + chunk)]);
            if (speech.IsEndpoint)
            {
                draft.Commit(speech.Text);
                speech.Reset();
            }
            else draft.SetPartial(speech.Text);
        }
        draft.Commit(speech.Finish());
        return draft.Render();
    }

    [Theory] // Issue 1
    [InlineData(0.3, 0)]
    [InlineData(0.7, 0)]
    [InlineData(0.9, 0)]
    [InlineData(1.1, 0)]
    [InlineData(1.6, 0)]
    [InlineData(3.0, 0)]
    [InlineData(0.9, 0.02)]
    [InlineData(1.1, 0.04)]
    [InlineData(3.0, 0.04)]
    public void AWordAfterAPauseIsNotForgotten(double pause, double noise)
    {
        double second = 1.5 + pause;
        (double, double, string)[] said = [(0.5, 1, "hello"), (1.1, 1.5, "john"), (second, second + 0.25, "new"), (second + 0.27, second + 0.6, "line"), (second + 0.6 + pause, second + 1 + pause, "thanks")];
        var sound = Sound(second + 3 + pause, noise, said);
        Assert.Equal("Hello john\nThanks", Dictate(new CarefulSpeech(new SlowModel(said), findCommands: true), sound));
        // Voice notes hand over a whole second at once.
        Assert.Equal("Hello john\nThanks", Dictate(new CarefulSpeech(new SlowModel(said), findCommands: false), sound, AudioTools.Rate));
    }

    [Fact] // Issue 1: the made-up model really has the fault, or the test above would prove nothing.
    public void WithoutCareTheWordIsLost()
    {
        (double, double, string)[] said = [(0.2, 0.7, "hello"), (1.9, 2.5, "enter")];
        Assert.Equal("Hello", Dictate(new SlowModel(said), Sound(5, 0, said)));
        Assert.Equal("Hello\n", Dictate(new CarefulSpeech(new SlowModel(said), findCommands: false), Sound(5, 0, said)));
    }

    [Fact] // Issue 1: the sound can end right behind the word.
    public void TheLastWordCountsAtTheEndOfTheSound()
    {
        (double, double, string)[] said = [(0.5, 1, "hello"), (1.9, 2.5, "enter")];
        Assert.Equal("Hello\n", Dictate(new CarefulSpeech(new SlowModel(said), findCommands: true), Sound(2.5, 0, said)));
    }

    [Fact] // Issue 1: a loud place must not keep a piece open for ever.
    public void APieceEndsAlsoWhereItIsNeverQuiet()
    {
        var model = new SlowModel((0.5, 1, "hello"));
        var speech = new CarefulSpeech(model, findCommands: true);
        double ended = 0;
        for (int i = 1; i <= 100 && ended == 0; i++)
        {
            // It gets louder all the time, so no moment is quiet.
            speech.Accept([.. Enumerable.Range(0, Chunk).Select(n => (float)(0.02 * i * Math.Sin(n)))]);
            if (speech.IsEndpoint) ended = i / 10.0;
        }
        Assert.InRange(ended, 4, 7);
    }

    [Theory] // Issue 2
    [InlineData("comma", "Comma.", 0, "Hello, john")]
    [InlineData("question-mark", "Question mark", 0, "Hello? John")]
    [InlineData("comma", "comma", 0.03, "Hello, john")]
    public void AMarkTheModelSwallowedIsReadAgain(string word, string alone, double noise, string expected)
    {
        (double, double, string)[] said = [(0.5, 1, "hello"), (1.4, 1.9, word), (2.3, 2.8, "john")];
        var model = new SlowModel(said).Swallows(word);
        model.Alone = sound =>
        {
            // The whole word, and not its neighbours.
            Assert.InRange(sound.Length / (double)AudioTools.Rate, 0.5, 0.95);
            return alone;
        };
        Assert.Equal(expected, Dictate(new CarefulSpeech(model, findCommands: true), Sound(4.5, noise, said)));
        Assert.Equal(1, model.ReadsAlone);
    }

    [Fact] // Issue 2
    public void AMarkAtTheEndOfTheSoundIsFoundToo()
    {
        (double, double, string)[] said = [(0.5, 1, "hello"), (1.4, 1.9, "comma")];
        Assert.Equal("Hello,", Dictate(new CarefulSpeech(new SlowModel(said) { Alone = _ => "Comma" }.Swallows("comma"), findCommands: true), Sound(1.9, 0, said)));
    }

    [Theory] // Issue 2: only an exact command counts, so a cough or half a sentence adds nothing.
    [InlineData("")]
    [InlineData("Come on")]
    [InlineData("comma and")]
    public void ASoundThatIsNoCommandAddsNothing(string alone)
    {
        (double, double, string)[] said = [(0.5, 1, "hello"), (1.4, 1.9, "cough"), (2.3, 2.8, "john")];
        Assert.Equal("Hello john", Dictate(new CarefulSpeech(new SlowModel(said) { Alone = _ => alone }.Swallows("cough"), findCommands: true), Sound(4.5, 0, said)));
    }

    [Fact] // Issue 2
    public void ACommandTheModelWroteIsNotWrittenTwice()
    {
        (double, double, string)[] said = [(0.5, 1, "hello"), (1.4, 1.9, "period"), (2.3, 2.8, "john")];
        var model = new SlowModel(said) { Alone = _ => "Period" };
        Assert.Equal("Hello. John", Dictate(new CarefulSpeech(model, findCommands: true), Sound(4.5, 0, said)));
        Assert.Equal(0, model.ReadsAlone);
    }

    [Fact] // Issue 2: speech without pauses, and voice notes, are never read again.
    public void ContinuousSpeechAndVoiceNotesAreLeftAlone()
    {
        (double, double, string)[] said = [.. Enumerable.Range(0, 20).Select(i => (0.3 + i * 0.4, 0.3 + i * 0.4 + 0.35, "word" + i))];
        var model = new SlowModel(said);
        Assert.Equal(string.Join(' ', said.Select(w => w.Item3)).Replace("word0", "Word0"), Dictate(new CarefulSpeech(model, findCommands: true), Sound(9, 0.02, said)));
        Assert.Equal(0, model.ReadsAlone);

        (double, double, string)[] note = [(0.5, 1, "hello"), (1.4, 1.9, "comma"), (2.3, 2.8, "john")];
        model = new SlowModel(note).Swallows("comma");
        Dictate(new CarefulSpeech(model, findCommands: false), Sound(4.5, 0, note));
        Assert.Equal(0, model.ReadsAlone);
    }

    [Fact] // Issues 1 and 2: both languages go through the same care, and only dictation looks for commands.
    public void TheAppUsesTheCarefulSpeech()
    {
        Assert.Contains("new CarefulSpeech((language == SpeechLanguage.Hebrew ? _hebrew : _english).Open(), commands && language == SpeechLanguage.English)", Source.Read("OfflineDictation.Android/SpeechModels.cs"));
        Assert.Contains("IDictationPlatform.OpenModel(SpeechLanguage language) => _models!.Open(language, commands: true)", Source.Read("OfflineDictation.Android/DictationService.cs"));
        Assert.Contains("IVoiceNotePlatform.OpenModel(SpeechLanguage language) => _models!.Open(language, commands: false)", Source.Read("OfflineDictation.Android/DictationService.VoiceNotes.cs"));
    }

    private static string Insert(string field, string after, params string[] pieces)
    {
        var phone = new FakeDictationPhone { Model = () => new FakeSpeech(pieces) };
        string text = field;
        phone.Write = (request, done) =>
        {
            bool written = false;
            done(InsertWriter.Write(request, new TargetField("chat", 7, 1, 1), _ => new Around(written ? text : field, after),
                add => (written, text) = (true, field + add), () => true, () => Task.CompletedTask).GetAwaiter().GetResult());
        };
        var box = new DictationViewModel(phone, SpeechLanguage.English);
        bool closed = false;
        box.Closed += () => closed = true;
        for (int i = 0; i < pieces.Length; i++) phone.Speak([i]);
        box.Insert();
        phone.Until(() => closed);
        return text;
    }

    [Theory] // Issue 3
    [InlineData("I want to say", "I want to say thank you")]
    [InlineData("I want to say ", "I want to say thank you")]
    [InlineData("Milk (", "Milk (thank you")]
    [InlineData("Milk,", "Milk, thank you")]
    [InlineData("אני רוצה לומר", "אני רוצה לומר thank you")]
    [InlineData("", "Thank you")]
    [InlineData("Good morning.", "Good morning. Thank you")]
    [InlineData("Is it done? ", "Is it done? Thank you")]
    [InlineData("He said \"yes.\"", "He said \"yes.\" Thank you")]
    [InlineData("Good morning\n", "Good morning\nThank you")]
    public void TextBehindAnUnfinishedSentenceStartsSmall(string field, string expected) => Assert.Equal(expected, Insert(field, "", "thank", "you"));

    [Theory] // Issue 3: only a capital the app gave is taken back.
    [InlineData("John", "I met John")]
    [InlineData("שלום", "I met שלום")]
    public void NamesAndHebrewStayAsTheyAre(string word, string expected) => Assert.Equal(expected, Insert("I met", "", word));

    [Fact] // Issue 3: the field has a small letter and the box a capital, and a retry still knows the text.
    public void ARetryKnowsTheTextWithTheSmallLetter()
    {
        var fields = new FakeFields { Seen = false };
        fields.Texts[0] = "";
        fields.Texts[1] = "I want to say";
        fields.Front = 1;
        var (tries, results) = (new InsertTries(), new List<InsertResult>());
        void Write() => fields.Write(new InsertRequest("Thank you", false, tries, CancellationToken.None, RaisedStart: true), results.Add);
        Write();
        fields.Seen = true;
        Write();
        Assert.Equal([InsertResult.NotConfirmed, InsertResult.Arrived], results);
        Assert.Equal("I want to say thank you", fields.Texts[1]);
    }

    [Theory] // Issue 4
    [InlineData("Thank you", "Thank you")]
    [InlineData("Thank you\nJohn", "Thank you\nJohn")]
    [InlineData("Thank you\n", "Thank you ↵\n", 10)]
    [InlineData("שלום\n\n", "שלום ↵\n↵\n", 5, 7)]
    [InlineData("\n", "↵\n", 0)]
    [InlineData("", "")]
    public void ALineBreakAtTheEndIsShown(string text, string shown, params int[] signs)
    {
        var (words, at) = LineSign.Show(text);
        Assert.Equal(shown, words);
        Assert.Equal(signs, at);
        Assert.All(at, i => Assert.Equal(LineSign.Sign, words[i]));
    }

    [Fact] // Issue 4: the sign is only drawn. It has a name for screen readers, and no other code knows it.
    public void TheSignNeverLeavesTheScreen()
    {
        Assert.Contains("TtsSpan.TextBuilder(Words.Get(\"New line\"))", Source.Read("OfflineDictation.Android/DictationService.cs"));
        var users = new[] { "OfflineDictation.Core", "OfflineDictation.Android" }
            .SelectMany(p => Directory.GetFiles(Source.At(p), "*.cs", SearchOption.TopDirectoryOnly))
            .Where(f => File.ReadAllText(f) is var code && (code.Contains("LineSign.") || code.Contains(LineSign.Sign))).Select(Path.GetFileName).Order();
        Assert.Equal(["DictationService.cs", "LineSign.cs"], users);
    }

    [Theory] // Issue 5
    [InlineData("The meeting moved to Monday bring your laptop", "The meeting moved to Monday.", "Bring your laptop.")]
    [InlineData("We need milk bread water", "We need.", "Milk.", "Bread.", "Water.")]
    [InlineData("Call him mark is here", "Call him.", "mark is here.")]
    [InlineData("I saw Mark Will Rose Red Sea", "I saw.", "Mark.", "Will.", "Rose.", "Red Sea.")]
    [InlineData("I know I'm late", "I know.", "I'm late.")]
    [InlineData("Go home. Bring it", "Go home.", "Period.", "Bring it.")]
    public void EverydayWordsStaySmallAfterAPause(string expected, params string[] pieces)
    {
        var draft = new Draft();
        foreach (string piece in pieces) draft.Commit(piece);
        Assert.Equal(expected, draft.Render());
    }
}
