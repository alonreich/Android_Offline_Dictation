using System.Globalization;

namespace OfflineDictation.Core;

public static class TextDirection
{
    public const char RightToLeftMark = '\u200F';

    public static bool HasHebrew(string text) => text.Any(IsHebrew);

    public static string ForInsert(string text) =>
        string.Join('\n', text.Split('\n').Select(line => HasHebrew(line) && !StartsRightToLeft(line) ? RightToLeftMark + line : line));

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
