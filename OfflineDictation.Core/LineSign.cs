namespace OfflineDictation.Core;

/// <summary>Makes line breaks at the end of the text visible.</summary>
public static class LineSign
{
    public const char Sign = '↵';

    /// <summary>The text with a sign before every line break at its end, and where the signs are.</summary>
    public static (string Text, IReadOnlyList<int> Signs) Show(string text)
    {
        string words = text.TrimEnd('\n');
        int breaks = text.Length - words.Length;
        if (breaks == 0) return (text, []);
        if (words.Length > 0 && words[^1] != ' ') words += " ";
        return (words + string.Concat(Enumerable.Repeat(Sign + "\n", breaks)), [.. Enumerable.Range(0, breaks).Select(i => words.Length + 2 * i)]);
    }
}
