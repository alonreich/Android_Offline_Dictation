using System.Text;

namespace OfflineDictation.Core;

public readonly record struct DictatedWord(string Text, bool Literal = false);

public static class WordCleaner
{
    private const string Edge = ".,;:?!\"()[]{}…-–—־״“”„«»";

    private static readonly HashSet<string> Fillers = new(StringComparer.OrdinalIgnoreCase)
    {
        "אה", "אהה", "אההה", "אהמ", "אהם", "אממ", "אמממ", "um", "umm", "uh", "uhh", "uhm", "erm",
    };

    private static readonly HashSet<string> Stutters = new(StringComparer.OrdinalIgnoreCase)
    {
        "אני", "אתה", "את", "הוא", "היא", "אנחנו", "הם", "זה", "של", "עם", "על", "אם", "גם", "אבל", "כי", "או", "יש",
        "i", "the", "a", "an", "to", "and", "we", "you", "it", "he", "she", "they", "is", "in", "of", "for", "but", "my",
    };

    private static readonly HashSet<string> SentenceStarters = new(StringComparer.Ordinal)
    {
        "The", "A", "An", "So", "And", "But", "Or", "This", "That", "These", "Those", "It", "He", "She", "We", "You", "They",
        "My", "Your", "Our", "Their", "In", "On", "At", "To", "For", "From", "With", "If", "When", "Then", "There", "Here",
        "No", "Yes", "Not", "What", "Why", "How", "Who", "Where", "Please", "Also", "Because", "Is", "Are", "Do", "Can",
    };

    public static List<DictatedWord> Split(string? modelText)
    {
        var result = new List<DictatedWord>();
        bool afterModelStop = false;
        foreach (string raw in (modelText ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            string word = Clean(raw);
            if (word.Length > 0)
            {
                if (afterModelStop && SentenceStarters.Contains(word)) word = word.ToLowerInvariant();
                result.Add(new DictatedWord(word));
            }
            afterModelStop = raw.AsSpan().TrimEnd("\"״”)").EndsWith(".") || raw.EndsWith('?') || raw.EndsWith('!');
        }
        return result;
    }

    public static bool IsFiller(string word) => Fillers.Contains(word);

    public static bool IsStutter(string previous, string word) =>
        Stutters.Contains(word) && string.Equals(previous, word, StringComparison.OrdinalIgnoreCase);

    private static string Clean(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        foreach (char c in raw)
        {
            bool niqqud = c is >= '\u0591' and <= '\u05BD' or '\u05BF' or '\u05C1' or '\u05C2' or '\u05C4' or '\u05C5' or '\u05C7';
            bool mark = c is '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069') or '\uFEFF';
            if (!niqqud && !mark) sb.Append(c);
        }
        string s = sb.ToString();
        int start = 0, end = s.Length;
        while (start < end && Edge.Contains(s[start]))
        {
            if (s[start] is '-' or '.' && start + 1 < end && char.IsAsciiDigit(s[start + 1])) break;
            start++;
        }
        while (end > start && Edge.Contains(s[end - 1])) end--;
        return s[start..end];
    }
}
