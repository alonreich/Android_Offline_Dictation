using System.Text.RegularExpressions;

namespace OfflineDictation.Core;

/// <summary>
/// What the chat shows next to one voice note. Lengths are every length-like number found there.
/// Day is null when no date label is on the screen. Exact is the length in seconds with decimals, when WhatsApp gives it.
/// Before is the day on a date line further down: this note was sent earlier. SameDay are the other notes on the screen with no date line between.
/// </summary>
public sealed record ShownNote(TimeOnly SentAt, IReadOnlyList<int> Lengths, DateOnly? Day = null, double? Exact = null)
{
    public DateOnly? Before { get; init; }
    public IReadOnlyList<ShownNote> SameDay { get; init; } = [];
}

/// <summary>A file that can be the note, with its length.</summary>
public sealed record Candidate<T>(T File, double Seconds, bool OnTime);

/// <summary>Remembers the last note that was not found, so the same advice is not given twice. In memory only.</summary>
public sealed class LastMiss
{
    private ShownNote? _note;

    /// <summary>True when this note was not found the last time either.</summary>
    public bool Again(ShownNote note)
    {
        bool same = _note is { } last && last.SentAt == note.SentAt && last.Lengths.SequenceEqual(note.Lengths) && (last.Day == note.Day || last.Day == null || note.Day == null);
        _note = note;
        return same;
    }

    public void Forget() => _note = null;
}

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
    /// The note as the chat shows it. While a note is paused partway, the number beside it is the position and not the length.
    /// The seek bar knows both. Its numbers are trusted only when one of them agrees with a shown number, because then it counts in milliseconds.
    /// </summary>
    public static ShownNote Shown(TimeOnly sentAt, IReadOnlyList<int> numbers, double? position = null, double? length = null)
    {
        double? exact = length >= 1000 ? length / 1000 : null;
        if (exact is not { } full) return new(sentAt, numbers);
        bool Near(double seconds) => numbers.Any(n => n > 0 && Math.Abs(n - seconds) <= 1.5);
        int[] whole = [(int)Math.Round(full)];
        // A length in whole seconds was rounded, so it cannot tell look-alikes apart.
        if (length % 1000 == 0) exact = null;
        if (numbers.Count == 0) return new(sentAt, whole, Exact: exact);
        if (Near(full)) return new(sentAt, [.. numbers.Where(n => Math.Abs(n - full) <= 1.5)], Exact: exact);
        return position is { } at && Near(at / 1000) ? new(sentAt, whole, Exact: exact) : new(sentAt, numbers);
    }

    /// <summary>
    /// Every file that can be this note. On time: saved within minutes of the shown time. Late: saved after that, but WhatsApp put the sending day in its name.
    /// Everywhere looks on all days by the clock time, for when the day is unknown or its answer was wrong. A file is opened only when its time or name fits.
    /// </summary>
    public static List<Candidate<T>> Find<T>(ShownNote note, IEnumerable<T> files, Func<T, double?> seconds, bool everywhere = false) where T : IRecording
    {
        var lengths = Lengths(note);
        var found = new List<Candidate<T>>();
        foreach (var file in files)
        {
            double after;
            if (note.Day is { } day && !everywhere) after = (file.At - day.ToDateTime(note.SentAt)).TotalMinutes;
            else
            {
                after = (file.At.TimeOfDay - note.SentAt.ToTimeSpan()).TotalMinutes;
                if (after < -720) after += 1440;
                if (after > 720) after -= 1440;
            }
            bool onTime = after is >= -1 and <= 5;
            if (!onTime && !(note.Day is { } sent && file.NameDay == sent && file.At > sent.ToDateTime(note.SentAt))) continue;
            if (seconds(file) is { } length && lengths.Any(l => Math.Abs(l - length) <= 1.01)) found.Add(new(file, length, onTime));
        }
        return found;
    }

    /// <summary>
    /// The files to offer, newest first. Sure is true only for a single one without doubt; anything else means: ask, never guess.
    /// Without an exact length, a file saved later on the same day is most likely another note, so it counts only when none was on time.
    /// Without a day, the notes around it tell the day: see <see cref="OnTheirDay"/>. Around holds what fits each of them.
    /// </summary>
    public static (List<T> Files, bool Sure) Pick<T>(ShownNote note, IReadOnlyList<Candidate<T>> found, bool everywhere = false, IReadOnlyList<IReadOnlyList<Candidate<T>>>? around = null) where T : IRecording
    {
        if (!everywhere && note.Day == null && note.Before is { } before) found = [.. found.Where(f => f.File.SentDay() < before)];
        IEnumerable<Candidate<T>> fits = found;
        bool doubt = everywhere;
        if (!everywhere && note.Exact is { } exact)
        {
            var closer = found.Where(f => Math.Abs(f.Seconds - exact) <= 0.15).ToList();
            if (closer.Count > 0) fits = closer;
            else doubt = true;
        }
        else if (!everywhere && found.Any(f => f.OnTime)) fits = found.Where(f => f.OnTime || DateOnly.FromDateTime(f.File.At) != note.Day);
        List<T> files = [.. fits.Select(f => f.File).OrderByDescending(f => f.SentDay()).ThenByDescending(f => f.At)];
        if (files.Count > 1 && !doubt && note.Day == null && OnTheirDay(files, around ?? []) is { } only) files = [only];
        return (files, files.Count == 1 && !doubt);
    }

    /// <summary>
    /// Notes with no date line between them were sent on one day. So the right file is the one on whose day every note around it has a file too.
    /// A note around it that has no file at all, such as one never downloaded, says nothing. Null when that leaves none or several: then ask.
    /// </summary>
    private static T? OnTheirDay<T>(List<T> files, IReadOnlyList<IReadOnlyList<Candidate<T>>> around) where T : IRecording
    {
        var others = around.Where(a => a.Count > 0).ToList();
        if (others.Count == 0) return default;
        var fit = files.Where(f => others.All(o => o.Any(c => !c.File.Equals(f) && c.File.SentDay() == f.SentDay()))).ToList();
        return fit.Count == 1 ? fit[0] : default;
    }

    /// <summary>Reads a length. A file that cannot be read, for example because it was just deleted, is left out and does not end the search.</summary>
    public static Func<T, double?> SkipUnreadable<T>(Func<T, double?> seconds, Action unreadable) => file =>
    {
        try { return seconds(file); }
        catch (Exception)
        {
            unreadable();
            return null;
        }
    };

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
