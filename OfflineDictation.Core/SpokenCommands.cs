namespace OfflineDictation.Core;

public static class SpokenCommands
{
    private static readonly (string[] Words, string Output)[] Phrases = new (string, string)[]
    {
        ("new line", "\n"), ("newline", "\n"), ("new row", "\n"), ("press enter", "\n"), ("enter", "\n"),
        ("period", "."), ("full stop", "."), ("comma", ","), ("semicolon", ";"), ("semi colon", ";"), ("semi-colon", ";"),
        ("question mark", "?"), ("exclamation mark", "!"), ("exclamation point", "!"), ("colon", ":"),
        ("שורה חדשה", "\n"), ("אנטר", "\n"), ("נקודה", "."), ("פסיק", ","), ("נקודה פסיק", ";"),
        ("סימן שאלה", "?"), ("סימן קריאה", "!"), ("נקודתיים", ":"),
    }
    .Select(p => (p.Item1.Split(' '), p.Item2))
    .OrderByDescending(p => p.Item1.Length)
    .ToArray();

    public static (int Length, string Output)? Match(IReadOnlyList<DictatedWord> words, int start)
    {
        foreach (var (phrase, output) in Phrases)
        {
            if (start + phrase.Length > words.Count) continue;
            int i = 0;
            while (i < phrase.Length && !words[start + i].Literal
                && string.Equals(words[start + i].Text, phrase[i], StringComparison.OrdinalIgnoreCase)) i++;
            if (i == phrase.Length) return (phrase.Length, output);
        }
        return null;
    }
}
