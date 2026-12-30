using System.Text.RegularExpressions;

namespace OfflineDictation.Core;

/// <summary>
/// What the chat shows next to one voice note. Lengths are every length-like number found there.
/// Day is null when no date label is on the screen. Exact is the length in seconds with decimals, when WhatsApp gives it.
/// </summary>
public sealed record ShownNote(TimeOnly SentAt, IReadOnlyList<int> Lengths, DateOnly? Day = null, double? Exact = null);

public static partial class VoiceNoteFinder
{
    [GeneratedRegex(@"(?<![\d:])(\d{1,2}):(\d{2})(?![\d:])\s*(am|pm|a\.m\.|p\.m\.|לפנה״צ|אחה״צ|לפנה""צ|אחה""צ)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Clock();

    public static TimeOnly? ReadTime(string? text)
    {
        // A hidden direction mark before the Hebrew word for "afternoon" would hide that word.
        var m = Clock().Match(TextDirection.WithoutMarks(text ?? ""));
        if (!m.Success) return null;
        int hour = int.Parse(m.Groups[1].Value), minute = int.Parse(m.Groups[2].Value);
        string half = m.Groups[3].Value.ToLowerInvariant();
        if (half.Length > 0) hour = hour % 12 + (half[0] is 'p' or 'א' ? 12 : 0);
        return hour < 24 && minute < 60 ? new TimeOnly(hour, minute) : null;
    }

    public static int? ReadLength(string? text)
    {
        var m = Clock().Match(TextDirection.WithoutMarks(text ?? ""));
        return m.Success && m.Groups[3].Length == 0 ? int.Parse(m.Groups[1].Value) * 60 + int.Parse(m.Groups[2].Value) : null;
    }

    /// <summary>
    /// Every file saved within minutes of the shown time and with the shown length, newest first.
    /// Clock time and length alone often fit recordings of several days, so more than one result means: ask, never guess.
    /// </summary>
    public static List<T> Find<T>(ShownNote note, IEnumerable<T> files, Func<T, DateTime> savedAt, Func<T, double?> seconds) where T : class
    {
        var lengths = Lengths(note);
        var found = new List<(T File, double Seconds)>();
        foreach (var file in files)
        {
            double late;
            if (note.Day is { } day) late = (savedAt(file) - day.ToDateTime(note.SentAt)).TotalMinutes;
            else
            {
                late = (savedAt(file).TimeOfDay - note.SentAt.ToTimeSpan()).TotalMinutes;
                if (late < -720) late += 1440;
                if (late > 720) late -= 1440;
            }
            if (late is < -1 or > 5) continue;
            if (seconds(file) is { } length && lengths.Any(l => Math.Abs(l - length) <= 1.01)) found.Add((file, length));
        }
        if (note.Exact is { } exact && found.Where(f => Math.Abs(f.Seconds - exact) <= 0.15).ToList() is { Count: > 0 } closer) found = closer;
        return [.. found.OrderByDescending(f => savedAt(f.File)).Select(f => f.File)];
    }

    /// <summary>
    /// For a recording that was downloaded long after it was sent: WhatsApp still puts the sending day in the file's name.
    /// Uses the exact length when it is known, otherwise the shown one.
    /// </summary>
    public static List<T> FindByName<T>(ShownNote note, IEnumerable<T> files, Func<T, DateOnly?> nameDay, Func<T, double?> seconds) where T : class
    {
        if (note.Day is not { } day) return [];
        var lengths = Lengths(note);
        return [.. files.Where(f => nameDay(f) == day && seconds(f) is { } length
            && (note.Exact is { } exact ? Math.Abs(exact - length) <= 0.15 : lengths.Any(l => Math.Abs(l - length) <= 1.01)))];
    }

    /// <summary>The day in a name like PTT-20261229-WA0044.opus.</summary>
    public static DateOnly? NameDay(string name) =>
        name.Length > 12 && name.StartsWith("PTT-", StringComparison.Ordinal) && DateOnly.TryParseExact(name.AsSpan(4, 8), "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var day) ? day : null;

    private static List<int> Lengths(ShownNote note)
    {
        var lengths = note.Lengths.Where(l => l > 0).Distinct().ToList();
        // The sending time can look like a length too.
        if (lengths.Count > 1) lengths.Remove(note.SentAt.Hour * 60 + note.SentAt.Minute);
        return lengths;
    }
}
