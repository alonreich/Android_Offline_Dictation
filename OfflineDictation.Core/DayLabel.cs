namespace OfflineDictation.Core;

public enum DayDetail { Day, Time, Seconds }

/// <summary>How much of a recording's time its key in the day list must show, so that no two keys look the same, also on different pages.</summary>
public static class DayLabel
{
    public static DayDetail For(DateTime at, IEnumerable<DateTime> all)
    {
        var sameDay = all.Where(o => o.Date == at.Date).ToList();
        if (sameDay.Count <= 1) return DayDetail.Day;
        return sameDay.Count(o => (o.Hour, o.Minute) == (at.Hour, at.Minute)) > 1 ? DayDetail.Seconds : DayDetail.Time;
    }
}
