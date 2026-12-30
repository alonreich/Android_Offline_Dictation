namespace OfflineDictation.Core;

/// <summary>
/// The day of each voice note on the screen. WhatsApp shows its date label only for a moment after scrolling, so a day is
/// remembered while the notes stay in place, also while a box of ours is open over them.
/// </summary>
public sealed class NoteDays<TPlace> where TPlace : notnull
{
    private readonly List<(TPlace Place, DateOnly? Day)> _known = [];

    public DateOnly? this[int number] => number < _known.Count ? _known[number].Day : null;

    public bool At(IReadOnlyList<TPlace> places) => places.Count == _known.Count && places.Zip(_known).All(x => x.First.Equals(x.Second.Place));

    /// <summary>What was read now. A day that cannot be read any more is kept only when nothing moved.</summary>
    public void Seen(IReadOnlyList<TPlace> places, IReadOnlyList<DateOnly?> days)
    {
        bool same = At(places);
        var now = places.Select((place, i) => (place, (i < days.Count ? days[i] : null) ?? (same ? _known[i].Day : null))).ToList();
        _known.Clear();
        _known.AddRange(now);
    }

    public void Forget() => _known.Clear();
}
