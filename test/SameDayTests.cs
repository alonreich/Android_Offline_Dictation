using OfflineDictation.Core;

namespace OfflineDictation.Tests;

/// <summary>No date on the screen: the notes around the tapped one tell its day, so the app does not have to ask.</summary>
public class SameDayTests
{
    private sealed record Saved(DateTime At, double Seconds) : IRecording
    {
        public DateOnly? NameDay => null;
    }

    private static readonly DateOnly July8 = new(2026, 7, 8);
    private static readonly ShownNote Tapped = new(new TimeOnly(15, 57), [34]), Next = new(new TimeOnly(16, 10), [12]), Third = new(new TimeOnly(16, 20), [50]);

    private static Saved File(DateOnly day, ShownNote note) => new(day.ToDateTime(note.SentAt).AddSeconds(20), note.Lengths[0]);

    // The tapped note fits on three days.
    private static readonly Saved[] Three = [File(July8, Tapped), File(July8.AddDays(30), Tapped), File(July8.AddDays(90), Tapped)];

    private static (List<Saved> Files, bool Sure) Pick(ShownNote note, IEnumerable<Saved> files, bool everywhere = false)
    {
        List<Saved> all = [.. files];
        List<Candidate<Saved>> Fits(ShownNote n) => VoiceNoteFinder.Find(n, all, f => f.Seconds, everywhere);
        return VoiceNoteFinder.Pick(note, Fits(note), everywhere, [.. note.SameDay.Select(Fits)]);
    }

    [Fact]
    public void ANoteOfTheSameDayTellsTheDay()
    {
        var (files, sure) = Pick(Tapped with { SameDay = [Next] }, [.. Three, File(July8, Next), File(July8.AddDays(5), Next)]);
        Assert.True(sure);
        Assert.Equal(Three[0], Assert.Single(files));
    }

    [Fact]
    public void AsksWhenTwoDaysFitAllNotes()
    {
        var (files, sure) = Pick(Tapped with { SameDay = [Next] }, [.. Three, File(July8, Next), File(July8.AddDays(30), Next)]);
        Assert.False(sure);
        Assert.Equal(3, files.Count);
    }

    [Fact]
    public void AThirdNoteDecidesBetweenTwoDays() =>
        Assert.True(Pick(Tapped with { SameDay = [Next, Third] }, [.. Three, File(July8, Next), File(July8.AddDays(30), Next), File(July8, Third)]).Sure);

    [Fact]
    public void AsksWhenTheNotesAroundDisagree() =>
        Assert.False(Pick(Tapped with { SameDay = [Next, Third] }, [.. Three, File(July8, Next), File(July8.AddDays(30), Third)]).Sure);

    [Fact]
    public void ANoteThatWasNeverDownloadedSaysNothing()
    {
        Assert.True(Pick(Tapped with { SameDay = [Next, Third] }, [.. Three, File(July8, Next)]).Sure);
        Assert.False(Pick(Tapped with { SameDay = [Third] }, Three).Sure);
    }

    [Fact]
    public void ANoteThatLooksTheSameDoesNotProveItself() => Assert.False(Pick(Tapped with { SameDay = [Tapped] }, Three).Sure);

    [Fact]
    public void ADateLineBelowRulesOutThatDayAndLater()
    {
        var (files, sure) = Pick(Tapped with { Before = July8.AddDays(30) }, Three);
        Assert.True(sure);
        Assert.Equal(Three[0], Assert.Single(files));
    }

    [Fact]
    public void WrongNoteStillListsEveryDay() =>
        Assert.Equal(3, Pick(Tapped with { SameDay = [Next], Before = July8.AddDays(30) }, [.. Three, File(July8, Next)], everywhere: true).Files.Count);

    [Fact]
    public void ALengthThatFitsNoFileStillAsks() =>
        Assert.False(Pick(Tapped with { Exact = 34.6, SameDay = [Next] }, [.. Three, File(July8, Next)]).Sure);
}
