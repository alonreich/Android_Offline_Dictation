namespace OfflineDictation.Core;

/// <summary>A piece of the model's text and when it was said, in seconds of all sound since the start or the last Finish.</summary>
public readonly record struct TimedText(string Text, double At);

/// <summary>A speech model that also tells when it heard each piece. After Finish, Pieces still belong to the text that Finish gave, until the next sound.</summary>
public interface ITimedRecognizer : IStreamingRecognizer
{
    IReadOnlyList<TimedText> Pieces { get; }

    /// <summary>Reads one short sound by itself, without touching what is being heard.</summary>
    string ReadAlone(float[] samples);
}

/// <summary>
/// Corrects two habits of the English model. It writes words late and would forget the word that is being said when a piece of text ends,
/// so a piece ends only while it is really quiet. And it takes a spoken "comma" or "question mark" for its own punctuation, which the app
/// throws away, so a short sound that left no word is read again by itself, and counts only when it is exactly a spoken command.
/// </summary>
public sealed class CarefulSpeech(ITimedRecognizer model, bool findCommands) : IStreamingRecognizer
{
    /// <summary>The model may still be busy with a word that ended this long ago.</summary>
    public const double QuietSeconds = 0.7;
    /// <summary>In a place that is never quiet a piece ends anyway after this long.</summary>
    public const double LongestWaitSeconds = 4;
    /// <summary>After a pause the model can be this late with a word.</summary>
    private const double LatestSeconds = 1.2;

    private readonly SoundWatch _watch = new();
    private double _waited;
    private string? _ended;

    public string Text => _ended ?? model.Text;
    public bool IsEndpoint => _ended != null;

    public void Accept(float[] samples)
    {
        _ended = null;
        model.Accept(samples);
        _watch.Add(samples);
        if (!model.IsEndpoint)
        {
            _waited = 0;
            return;
        }
        _waited += (double)samples.Length / AudioTools.Rate;
        if (_watch.QuietFor < QuietSeconds && _waited < LongestWaitSeconds) return;
        _ended = WithCommands(model.Text);
    }

    public void Reset()
    {
        _ended = null;
        _waited = 0;
        model.Reset();
    }

    public string Finish()
    {
        _ended = null;
        _waited = 0;
        _watch.End();
        return WithCommands(model.Finish());
    }

    public void Dispose() => model.Dispose();

    private string WithCommands(string text)
    {
        ShortSound[] alone = [.. _watch.Alone];
        _watch.Alone.Clear();
        if (!findCommands || alone.Length == 0) return text;
        var pieces = model.Pieces;
        // Without the time of every piece nobody knows where a command belongs.
        if (string.Concat(pieces.Select(p => p.Text)).Trim() != text.Trim()) return text;
        var parts = pieces.Select(p => p.Text).ToList();
        for (int i = alone.Length - 1; i >= 0; i--)
        {
            var sound = alone[i];
            if (pieces.Any(p => p.At >= sound.Start - 0.1 && p.At <= sound.End + 0.1 && p.Text.Any(char.IsLetterOrDigit))) continue;
            var words = WordCleaner.Split(model.ReadAlone(sound.Samples));
            if (SpokenCommands.Match(words, 0) is not { } command || command.Length != words.Count) continue;
            int at = 0;
            while (at < pieces.Count && pieces[at].At < sound.Start) at++;
            // Never inside a word.
            while (at < pieces.Count && at > 0 && !pieces[at].Text.StartsWith(' ') && pieces[at].Text.Any(char.IsLetterOrDigit)) at++;
            // The model can also be late with it, and then it is there already.
            var near = WordCleaner.Split(string.Concat(pieces.Where(p => p.At >= sound.Start - 0.3 && p.At <= sound.End + LatestSeconds).Select(p => p.Text)));
            if (Enumerable.Range(0, near.Count).Any(n => SpokenCommands.Match(near, n)?.Output == command.Output)) continue;
            parts.Insert(at, " " + string.Join(' ', words.Select(w => w.Text)) + " ");
        }
        return string.Concat(parts).Trim();
    }
}
