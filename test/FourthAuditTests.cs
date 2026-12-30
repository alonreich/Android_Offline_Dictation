using System.Text.RegularExpressions;
using OfflineDictation.Core;

namespace OfflineDictation.Tests.Regression;

/// <summary>The bugs of the fourth UI audit (2026-12-30): Hebrew, large text, cards. The numbers are those of that list.</summary>
[Collection(LanguageTests.Name)]
public class FourthAuditTests
{
    private const string Android = "OfflineDictation.Android/", Rlm = "\u200F";
    private static readonly string Service = Source.Read(Android + "DictationService.cs"), Notes = Source.Read(Android + "DictationService.VoiceNotes.cs"),
        Cards = Source.Read(Android + "DictationService.FolderGuide.cs"), Alerts = Source.Read(Android + "DictationService.Alerts.cs");

    /// <summary>Says the parts one after another into the same field. After each part but the last the look cannot see what was written.</summary>
    private static string Written(string there, bool stripsMarks, params string[] drafts)
    {
        var fields = new FakeFields { Front = 1 };
        fields.Texts[1] = there;
        var tries = new InsertTries();
        for (int i = 0; i < drafts.Length; i++)
        {
            fields.Seen = i == drafts.Length - 1;
            InsertResult? result = null;
            fields.Write(new InsertRequest(drafts[i], false, tries, default), r => result = r);
            if (stripsMarks) fields.Texts[1] = TextDirection.WithoutMarks(fields.Texts[1]);
            Assert.Equal(fields.Seen ? InsertResult.Arrived : InsertResult.NotConfirmed, result);
        }
        return fields.Texts[1];
    }

    [Theory] // Issue 1: Hebrew after English added a hidden mark in front, so what was already there was not recognised.
    [InlineData("WhatsApp זה טוב", "WhatsApp", "WhatsApp זה טוב")]
    [InlineData("שלום Google works", "שלום", "שלום Google works")]
    [InlineData("WhatsApp, זה טוב?", "WhatsApp,", "WhatsApp, זה טוב?")]
    [InlineData("WhatsApp? כן. OK!", "WhatsApp?", "WhatsApp? כן.", "WhatsApp? כן. OK!")]
    [InlineData("WhatsApp זה טוב", "WhatsApp", "WhatsApp זה", "WhatsApp זה טוב", "WhatsApp זה טוב")]
    [InlineData("שלום\nWhatsApp זה טוב", "שלום\nWhatsApp", "שלום\nWhatsApp זה טוב")]
    [InlineData("Hello\nשלום\n" + Rlm + "ok טוב", "Hello", "Hello\nשלום", "Hello\nשלום\nok טוב")]
    [InlineData(Rlm + "ok טוב\nBye", "ok טוב", "ok טוב\nBye")]
    public void ARetryAfterAChangeOfDirectionWritesEveryPartOnce(string expected, params string[] drafts)
    {
        Assert.Equal(expected, Written("", false, drafts));
        // Some apps throw the marks away.
        Assert.Equal(TextDirection.WithoutMarks(expected), Written("", true, drafts));
    }

    [Fact] // An older copy of the same words is not the text that was tried.
    public void AnOldCopyWithAMarkIsStillNotTakenForTheNewOne()
    {
        string there = Rlm + "ok טוב ";
        Assert.Equal(there + Rlm + "ok טוב ועוד", Written(there, false, "ok טוב", "ok טוב ועוד"));
        Assert.Equal("ok טוב ועוד", InsertRules.Missing(there, "ok טוב", "ok טוב ועוד", alreadyThere: 1));
    }

    [Theory] // Issue 9
    [InlineData("(", "hello", "hello")]
    [InlineData("ראה [", "שלום", "שלום")]
    [InlineData("ב-", "WhatsApp", "WhatsApp")]
    [InlineData("ב־", "WhatsApp", "WhatsApp")]
    [InlineData("ב-" + Rlm, "WhatsApp", "WhatsApp")]
    [InlineData("-", "item", " item")]
    [InlineData("5 -", "item", " item")]
    [InlineData("שלום", ", Google זה טוב", Rlm + ", Google זה טוב")]
    [InlineData("שלום", "עולם", " עולם")]
    [InlineData("שלום", "Google טוב", " " + Rlm + "Google טוב")]
    [InlineData("שלום " + Rlm, "עולם", "עולם")]
    [InlineData(Rlm, "עולם", "עולם")]
    [InlineData("(שלום)", "עולם", " עולם")]
    public void SpacesFollowWhatTheUserSees(string before, string draft, string expected) => Assert.Equal(expected, InsertRules.Prepare(before, draft));

    [Fact]
    public void AMarkBehindTheCursorDoesNotDecideAboutTheSpace()
    {
        Assert.Equal("שלום", InsertRules.Prepare("", "שלום", Rlm + ", ok"));
        Assert.Equal("שלום ", InsertRules.Prepare("", "שלום", Rlm + "ok"));
    }

    [Fact] // Issue 7: one word for Undo and Cancel. Issue 8: the arrow pointed back to the first step.
    public void HebrewUndoAndTheArrowSayWhatTheyMean()
    {
        try
        {
            Words.Hebrew = true;
            Assert.Equal("החזר", Words.Get("Undo"));
            Assert.Equal("ביטול", Words.Get("Cancel"));
            foreach (string other in new[] { "Pause", "Resume", "Clear", "Close", "Copy", "Insert", "Back", "Try again" }) Assert.NotEqual(Words.Get("Undo"), Words.Get(other));
            // The mark in front keeps the line right-to-left when the phone's own name for the list is English.
            Assert.Equal(Rlm + "אפליקציות ← Offline Dictation", Words.Get("{0} → Offline Dictation", "אפליקציות"));
            Words.Hebrew = false;
            Assert.Equal("Downloaded apps → Offline Dictation", Words.Get("{0} → Offline Dictation", "Downloaded apps"));
        }
        finally { Words.Hebrew = false; }
        Assert.Contains("Words.Get(\"{0} → Offline Dictation\"", Source.Read(Android + "Guard.cs"));
    }

    [Fact] // Issue 12
    public void TwoRecordingsOfOneDayNeverLookTheSame()
    {
        var at = new DateTime(2026, 12, 26, 12, 0, 5);
        FakeRecording day = new(at), later = new(at.AddMinutes(2)), sameMinute = new(at.AddSeconds(20)), other = new(at.AddDays(-1));
        Assert.Equal(DayDetail.Day, DayLabel.For(other, [day, other]));
        Assert.Equal(DayDetail.Time, DayLabel.For(day, [other, other, day, later]));
        Assert.Equal(DayDetail.Seconds, DayLabel.For(day, [day, later, sameMinute]));
        Assert.Equal(DayDetail.Time, DayLabel.For(later, [day, later, sameMinute]));
        // The whole list, not the page.
        Assert.Contains("DayLabel.For(saved, fits)", Notes);
    }

    // Issue 13. Made-up labels only: whether WhatsApp really shows these forms is not verified.
    [Theory]
    [InlineData("3:05 \u200Fאחה״צ", 15, 5)]
    [InlineData("\u200F3:05\u200F אחה\"צ", 15, 5)]
    [InlineData("\u200E12:05\u00A0\u200Eלפנה״צ", 0, 5)]
    [InlineData("12:05 \u2067אחה״צ\u2069", 12, 5)]
    [InlineData("3:05\u202F\u200EPM", 15, 5)]
    [InlineData("\u200F15:05", 15, 5)]
    public void HiddenMarksDoNotChangeTheTime(string text, int hour, int minute) => Assert.Equal(new TimeOnly(hour, minute), VoiceNoteFinder.ReadTime(text));

    [Fact]
    public void ATimeWithAHalfOfTheDayIsNoLength() => Assert.Null(VoiceNoteFinder.ReadLength("3:05 \u200Fאחה״צ"));

    [Theory]
    [InlineData("26 בדצמ׳ 2026", "2026-12-26")]
    [InlineData("26 בדצמ׳", "2026-12-26")]
    [InlineData("\u200F31 דצמ׳", "2025-12-31")]
    [InlineData("1 בינו׳ 2026", "2026-01-01")]
    [InlineData("5 ביוני 2026", "2026-06-05")]
    [InlineData("5 ביולי 2026", "2026-07-05")]
    // These can mean two days, or are no date: ask, never guess.
    [InlineData("3/4/2026", null)]
    [InlineData("03.04.26", null)]
    [InlineData("3 4", null)]
    [InlineData("5 יו׳ 2026", null)]
    [InlineData("31 בנוב׳ 2026", null)]
    [InlineData("נוב׳ 2026", null)]
    public void ShortHebrewMonthsAreReadAndUnclearDatesAreNot(string text, string? expected) =>
        Assert.Equal(expected, ChatDay.Read(text, new DateOnly(2026, 12, 30))?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));

    [Fact] // Issue 2: checked on the phone; this keeps the bars in the sum.
    public void ACardLeavesRoomForThePhonesButtons()
    {
        Assert.Contains("p.Y = gap + bars.Bottom;", Cards);
        Assert.Contains("MeasureSpecMode.AtMost", Cards);
        // For a moment the phone may report no bar at all.
        Assert.Contains("KeepCardClear();\n        CheckFront();", Service);
    }

    [Fact] // Issue 3: cards are narrow also on a phone on its side.
    public void KeysOnACardStackInBothPositions()
    {
        Assert.Contains("CardRow(params PressButton[] buttons) => Row(BigText && buttons.Length > 2, buttons);", Service);
        foreach (string file in new[] { Cards, Alerts }) Assert.DoesNotMatch(@"[^d]Row\(", file);
        Assert.DoesNotMatch(@"card\.AddView\((from == 0 \? )?Row\(", Notes);
    }

    [Fact] // Issues 4 and 10
    public void KeysInARowAreEqualAndHaveRoomForTwoLines()
    {
        Assert.Contains("BaselineAligned = false", Service);
        Assert.Contains("new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.MatchParent, 1);\n            lp.SetMargins", Service);
        string key = Source.Read(Android + "PressButton.cs");
        Assert.Contains("SetPadding(side, edge, side, edge);", key);
        // Without it a key that gets new words while another key appears keeps its old height.
        Assert.Matches(@"void OnTextChanged\([^)]*\)\s+\{[^}]*RequestLayout\(\);", key);
    }

    [Fact] // Issue 5
    public void ARedrawnBoxGoesBackToTheReadingPlace()
    {
        Assert.Matches(@"_readAt \?\?= FirstInSight\(\);\s+Remove\(ref _box\);", Service);
        Assert.Contains("text.LayoutChange += BackToPlace;", Service);
        // Both boxes tell which text it is, and a closed one leaves nothing for the next.
        Assert.Equal((1, 1), (Regex.Count(Service, "_reading = views.Text;"), Regex.Count(Notes, "_reading = text;")));
        Assert.Contains("_dictation = null;\n        _readAt = null;", Service);
        Assert.Contains("_note = null;\n        _readAt = null;", Notes);
    }

    [Fact] // Issue 6
    public void AnOpenCardIsDrawnAgainWhenThePhoneChanges()
    {
        Assert.Contains("if (_cardFor != Appearance) RedrawCard();", Service);
        Assert.Contains("_cardFor = Appearance;", Cards);
        // The words are looked up while drawing, so they follow the language.
        Assert.Contains("ShowCard(() => AlertCard(Now()), () => Now().Title);", Alerts);
    }

    [Fact] // Issue 11
    public void AQuestionHasTheWarningColour() => Assert.Contains("if (now.Confirming != BoxAction.None) status.SetTextColor(Look.Of(this).Warn);", Service);
}
