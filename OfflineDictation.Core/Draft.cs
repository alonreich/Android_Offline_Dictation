using System.Text;

namespace OfflineDictation.Core;

public readonly record struct DraftLine(string Text, bool RightToLeft);

public sealed class Draft
{
    private readonly List<DictatedWord> _words = [];
    private List<DictatedWord> _partial = [];
    // Every cleared text, newest last.
    private readonly Stack<List<DictatedWord>> _cleared = new();

    public bool IsEmpty => _words.Count == 0 && _partial.Count == 0;

    /// <summary>True when Undo would bring back cleared text or turn a spoken command back into its word.</summary>
    public bool CanUndo => _cleared.Count > 0 || LastCommand([.. _words, .. _partial]) != null;

    /// <summary>Puts text from before in front. It is kept exactly as it is.</summary>
    public void Restore(string text) => _words.Insert(0, new DictatedWord(text, true));

    public void SetPartial(string? modelText) => _partial = WordCleaner.Split(modelText);

    public void Commit(string? modelText)
    {
        _partial = [];
        _words.AddRange(WordCleaner.Split(modelText));
    }

    public void CommitPartial()
    {
        _words.AddRange(_partial);
        _partial = [];
    }

    public void Clear()
    {
        if (IsEmpty) return;
        _cleared.Push([.. _words, .. _partial]);
        _words.Clear();
        _partial = [];
    }

    /// <summary>The last spoken command becomes a word again. Without one, the text cleared last comes back in front of what was said since.</summary>
    public bool Undo()
    {
        if (LastCommand(_words) is { } found)
        {
            for (int i = found.Start; i < found.Start + found.Length; i++) _words[i] = _words[i] with { Literal = true };
            return true;
        }
        if (!_cleared.TryPop(out var cleared)) return false;
        _words.InsertRange(0, cleared);
        return true;
    }

    private static (int Start, int Length)? LastCommand(List<DictatedWord> words)
    {
        (int Start, int Length)? last = null;
        for (int i = 0; i < words.Count;)
        {
            if (SpokenCommands.Match(words, i) is { } command)
            {
                last = (i, command.Length);
                i += command.Length;
            }
            else i++;
        }
        return last;
    }

    public string Render()
    {
        List<DictatedWord> words = [.. _words, .. _partial];
        var sb = new StringBuilder();
        string? previousWord = null;
        bool capitalNext = true;
        for (int i = 0; i < words.Count;)
        {
            if (SpokenCommands.Match(words, i) is { } command)
            {
                sb.Append(command.Output);
                capitalNext = command.Output is "\n" or "." or "?" or "!";
                previousWord = null;
                i += command.Length;
                continue;
            }
            var (word, literal) = words[i++];
            if (!literal && (WordCleaner.IsFiller(word) || previousWord != null && WordCleaner.IsStutter(previousWord, word))) continue;
            if (sb.Length > 0 && sb[^1] != '\n') sb.Append(' ');
            sb.Append(capitalNext && char.IsAsciiLetterLower(word[0]) ? char.ToUpperInvariant(word[0]) + word[1..] : word);
            // Only text from before can end a sentence by itself; dictated words have no marks at their end.
            capitalNext = word[^1] is '\n' or '.' or '?' or '!';
            previousWord = word;
        }
        return sb.ToString();
    }

    public IReadOnlyList<DraftLine> Lines() =>
        Render().Split('\n').Select(line => new DraftLine(line, TextDirection.HasHebrew(line))).ToArray();
}
