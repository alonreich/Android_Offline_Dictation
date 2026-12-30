using System.Text.RegularExpressions;

namespace OfflineDictation.Core;

/// <summary>Reads the date labels of a chat: Today, Yesterday, a weekday, or a date, in English and Hebrew.</summary>
public static partial class ChatDay
{
    private static readonly string[] Months = ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];
    private static readonly string[] HebrewMonths = ["ינואר", "פברואר", "מרץ", "אפריל", "מאי", "יוני", "יולי", "אוגוסט", "ספטמבר", "אוקטובר", "נובמבר", "דצמבר"];
    // Short forms such as "דצמ׳", without their sign. The other months have none.
    private static readonly string[] ShortHebrewMonths = ["ינו", "פבר", "מרץ", "אפר", "מאי", "יוני", "יולי", "אוג", "ספט", "אוק", "נוב", "דצמ"];
    private static readonly string[] HebrewDays = ["ראשון", "שני", "שלישי", "רביעי", "חמישי", "שישי", "שבת"];

    [GeneratedRegex(@"[A-Za-zא-ת]+|\d+")]
    private static partial Regex Words();

    public static DateOnly? Read(string? text, DateOnly today)
    {
        // A label is short. Longer text is a message that only mentions a date.
        if (text is not { Length: > 0 and <= 40 }) return null;
        var words = Words().Matches(text).Select(m => m.Value.ToLowerInvariant()).ToList();
        if (words.Count is 0 or > 5) return null;
        if (words is ["today"] or ["היום"]) return today;
        if (words is ["yesterday"] or ["אתמול"]) return today.AddDays(-1);
        var numbers = words.Where(w => char.IsDigit(w[0])).Select(w => w.Length <= 4 ? int.Parse(w) : -1).ToList();
        int month = words.Select(Month).FirstOrDefault(m => m > 0);
        if (month > 0 && numbers.Count is 1 or 2)
        {
            int day = numbers.FirstOrDefault(n => n is > 0 and <= 31), year = numbers.FirstOrDefault(n => n > 1999);
            if (day == 0 || numbers.Count == 2 && year == 0) return null;
            if (year > 0) return Date(year, month, day);
            // Without a year it is the latest such day that is not in the future.
            return Date(today.Year, month, day) is { } d && d <= today ? d : Date(today.Year - 1, month, day);
        }
        if (numbers.Count == 0 && words.Count <= 2 && Weekday(words[^1]) is { } weekday)
        {
            int back = ((int)today.DayOfWeek - weekday + 7) % 7;
            return today.AddDays(back == 0 ? -7 : -back);
        }
        // Dates written only with numbers are left out: 3/4 can mean two different days.
        return null;
    }

    private static int Month(string word)
    {
        int english = word.Length >= 3 ? Array.FindIndex(Months, m => word.StartsWith(m, StringComparison.Ordinal)) : -1;
        if (english >= 0) return english + 1;
        int hebrew = In(HebrewMonths);
        return (hebrew >= 0 ? hebrew : In(ShortHebrewMonths)) + 1;

        int In(string[] months) => Array.FindIndex(months, m => word == m || word == "ב" + m);
    }

    private static int? Weekday(string word)
    {
        for (int i = 0; i < 7; i++)
            if (word == ((DayOfWeek)i).ToString().ToLowerInvariant() || word == HebrewDays[i]) return i;
        return null;
    }

    private static DateOnly? Date(int year, int month, int day) => day <= DateTime.DaysInMonth(year, month) ? new DateOnly(year, month, day) : null;
}
