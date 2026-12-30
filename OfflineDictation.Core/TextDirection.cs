using System.Globalization;

namespace OfflineDictation.Core;

public static class TextDirection
{
    public const char RightToLeftMark = '\u200F';

    public static bool HasHebrew(string text) => text.Any(IsHebrew);

    /// <param name="continues">The first line goes on behind words that are already in the field, so a mark there comes too late.</param>
    public static string ForInsert(string text, bool continues = false) =>
        string.Join('\n', text.Split('\n').Select((line, i) => (i > 0 || !continues) && HasHebrew(line) && !StartsRightToLeft(line) ? RightToLeftMark + line : line));

    /// <summary>An invisible sign that only steers the direction.</summary>
    public static bool IsMark(char c) => c is '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');

    /// <summary>The text as the user sees it, to compare or read it.</summary>
    public static string WithoutMarks(string text) => text.Any(IsMark) ? string.Concat(text.Where(c => !IsMark(c))) : text;

    private static bool StartsRightToLeft(string line)
    {
        foreach (char c in line)
        {
            if (IsHebrew(c)) return true;
            if (char.IsLetter(c)) return false;
        }
        return false;
    }

    private static bool IsHebrew(char c) =>
        c is >= '\u05D0' and <= '\u05F2' or >= '\uFB1D' and <= '\uFB4F' && char.GetUnicodeCategory(c) == UnicodeCategory.OtherLetter;
}
