namespace OfflineDictation.Core;

/// <summary>A saved recording. At is when it was saved; NameDay is the sending day in its file name, when there is one.</summary>
public interface IRecording
{
    DateTime At { get; }
    DateOnly? NameDay { get; }
}

public enum DayDetail { Day, Time, Seconds }

/// <summary>What the user must look at to choose between recordings.</summary>
public enum Choice { Day, Time, OnlyOne }

/// <summary>How much of a recording's time its key in the day list must show, so that no two keys look the same, also on different pages.</summary>
public static class DayLabel
{
    /// <summary>The day the chat shows. A note can be downloaded long after it was sent.</summary>
    public static DateOnly SentDay(this IRecording recording) =>
        recording.NameDay is { } named && named < DateOnly.FromDateTime(recording.At) ? named : DateOnly.FromDateTime(recording.At);

    /// <summary>Saved on a later day than it was sent, so its saving time says nothing about the note.</summary>
    public static bool CameLate(this IRecording recording) => recording.SentDay() != DateOnly.FromDateTime(recording.At);

    public static DayDetail For<T>(T one, IReadOnlyList<T> all) where T : IRecording
    {
        // The only key has its time beside it, to compare with the note.
        if (all.Count == 1) return one.CameLate() ? DayDetail.Day : DayDetail.Time;
        var sameDay = all.Where(o => o.SentDay() == one.SentDay()).ToList();
        if (sameDay.Count <= 1) return DayDetail.Day;
        static long Minute(T r) => r.At.Ticks / TimeSpan.TicksPerMinute;
        return sameDay.Count(o => Minute(o) == Minute(one)) > 1 ? DayDetail.Seconds : DayDetail.Time;
    }

    public static Choice Between<T>(IReadOnlyList<T> all) where T : IRecording =>
        all.Count == 1 ? Choice.OnlyOne : all.Select(r => r.SentDay()).Distinct().Count() == 1 ? Choice.Time : Choice.Day;
}
