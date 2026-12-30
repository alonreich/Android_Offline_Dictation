using System.Text;

namespace OfflineDictation.Core;

public readonly record struct DraftLine(string Text, bool RightToLeft);

public sealed class Draft
{
    private readonly List<DictatedWord> _words = [];
    private List<DictatedWord> _partial = [];
    // Every cleared text, newest last.
    private readonly List<(List<DictatedWord> Words, string Text)> _cleared = [];
    // How many of them came from older boxes. They are the first ones.
    private int _older;

    public bool IsEmpty => _words.Count == 0 && _partial.Count == 0;

    /// <summary>True when Undo would bring back cleared text or turn a spoken command back into its word.</summary>
    public bool CanUndo => _cleared.Count > 0 || LastCommand([.. _words, .. _partial]) != null;

    /// <summary>Puts text from before in front. It is kept exactly as it is.</summary>
    public void Restore(string text) => _words.Insert(0, new DictatedWord(text, true));

    /// <summary>The text cleared last, as it was shown. Empty when nothing was cleared.</summary>
    public string LastCleared => _cleared.Count > 0 ? _cleared[^1].Text : "";

    /// <summary>Text that was cleared in the box before this one: Undo brings it back here.</summary>
    public void RestoreCleared(string text) => AddOlder(text);

    /// <summary>The same, when it comes late: what was cleared in this box is newer, so Undo brings that back first.</summary>
    public void AddOlder(string text) => _cleared.Insert(_older++, ([new DictatedWord(text, true)], text));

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
        _cleared.Add(([.. _words, .. _partial], Render()));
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
        if (_cleared.Count == 0) return false;
        var cleared = _cleared[^1];
        _cleared.RemoveAt(_cleared.Count - 1);
        _older = Math.Min(_older, _cleared.Count);
        _words.InsertRange(0, cleared.Words);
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

    /// <summary>The first letter is a capital only because a text starts there. Behind an unfinished sentence it must be small.</summary>
    public bool RaisedStart { get; private set; }

    public string Render()
    {
        List<DictatedWord> words = [.. _words, .. _partial];
        var sb = new StringBuilder();
        string? previousWord = null;
        bool capitalNext = true;
        RaisedStart = false;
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
            RaisedStart |= sb.Length == 0 && char.IsAsciiLetterLower(word[0]);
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
